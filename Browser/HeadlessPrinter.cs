// =============================================================================
// GPAL - Generally Positive Automation Library
// Copyright © 2026 Software Decisions, Inc. All rights reserved.
//
// This file is part of GPAL.
// Licensed under the Apache License, Version 2.0
//
// Primary development, architecture, and vision by Michael B. Vederman,
// CEO of Software Decisions, Inc., Texas.
//
// Internal development maintained privately.
// Public releases appear on GitHub: https://github.com/SoftwareDecisionsInc/GPAL.
//
// See LICENSE for full terms.
// =============================================================================

using System;
using System.IO;
using static GenerallyPositive.Enums;

namespace GenerallyPositive.Browser
{
    /// <summary>
    /// Prints an HTML file to a PDF with a headless Chrome or Edge of its own, which opens no window, prints, and
    /// exits. Browser's PrintToPDF and the converter's RenderTo both print through it.
    /// </summary>
    internal static class HeadlessPrinter
    {
        /// <summary>
        /// Prints <paramref name="htmlPath"/> to <paramref name="pdfPath"/>. The printing browser gets a new temp
        /// profile, because a launch on a profile already open is handed to the browser running there as a new tab,
        /// which never prints, and the profile is removed after. Chrome is used when the caller prefers it or names
        /// neither, Edge when the caller prefers it or Chrome is not installed; Firefox has no print to PDF on its
        /// command line.
        /// </summary>
        /// <param name="htmlPath">The HTML file to print</param>
        /// <param name="pdfPath">The PDF to write</param>
        /// <param name="preferred">The browser the caller drives, Chrome or Edge to print with that one; null or
        /// Firefox for Chrome, then Edge</param>
        /// <param name="waitMs">How long the printing browser is given to finish</param>
        /// <param name="doing">The name the events give the printing, such as PrintToPDF</param>
        /// <param name="failure">The event type a failed print publishes</param>
        /// <param name="sender">The object the events are published for</param>
        /// <param name="objectType">Its type, for the events</param>
        /// <returns>True when the browser printed and exited cleanly</returns>
        internal static bool PrintHtmlToPdf(string htmlPath, string pdfPath, BrowserType? preferred, int waitMs, string doing, GPALEventType failure, object sender, GPALObjectType objectType)
        {
            bool retVal = false;
            string printerPath = null;

            if (BrowserType.Chrome == preferred)
                printerPath = Puppeteer.GetChromePath();
            else if (BrowserType.Edge == preferred)
                printerPath = Puppeteer.GetEdgePath();
            else
            {
                printerPath = Puppeteer.GetChromePath();
                if (string.IsNullOrEmpty(printerPath) || false == File.Exists(printerPath))
                    printerPath = Puppeteer.GetEdgePath();
            }

            if (string.IsNullOrEmpty(printerPath) || false == File.Exists(printerPath))
            {
                GPAL.PublishSimpleEvent(failure,
                    $"{doing} needs Chrome or Edge installed, neither was found to print [{pdfPath}]",
                    sender, objectType);
            }
            else
            {
                string printerProfile = ChromeProfileManager.NewTempProfilePath();

                // a file url with each character a url gives meaning to, such as # or %, escaped, so a folder named
                // C# reports opens the file itself
                string fileUrl = new Uri(Path.GetFullPath(htmlPath)).AbsoluteUri;
                string printerArgs = "--headless --disable-gpu --no-first-run --no-default-browser-check"
                    + $" --user-data-dir=\"{printerProfile}\""
                    + " --no-pdf-header-footer"
                    + $" --print-to-pdf=\"{Path.GetFullPath(pdfPath)}\""
                    + $" \"{fileUrl}\"";

                // the temp profile is removed even when the printing browser cannot be started or waited on
                try
                {
                    using (System.Diagnostics.Process pdfPrinter = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(printerPath, printerArgs)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }))
                    {
                        bool exitedCleanly = pdfPrinter.WaitForExit(waitMs);

                        if (!exitedCleanly)
                        {
                            try
                            {
                                if (!pdfPrinter.HasExited)
                                    pdfPrinter.Kill();
                            }
                            catch { }

                            GPAL.PublishSimpleEvent(failure,
                                $"{doing} process did not exit cleanly (timeout)",
                                sender, objectType);
                        }
                        else if (pdfPrinter.ExitCode != 0)
                        {
                            GPAL.PublishSimpleEvent(failure,
                                $"{doing} exited with code [{pdfPrinter.ExitCode}]",
                                sender, objectType);
                        }
                        else
                            retVal = true;
                    }
                }
                finally
                {
                    ChromeProfileManager.RemoveTempUserProfile(printerProfile);
                }
            }

            return retVal;
        }
    }
}
