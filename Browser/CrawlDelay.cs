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

namespace GenerallyPositive.Browser
{
    /// <summary>
    /// The Crawl-delay of the site a browser last went to. WithRespectCrawlDelay hands it back where it is declared
    /// and the browser fills it in each time GoTo, NewTab or OpenWindow goes to a page. An address that is not a
    /// page, such as a .xml, .json or .pdf file, is gone to with no wait and leaves it as it was.
    /// </summary>
    /// <example>
    /// <code>
    ///     IBrowser browser = GPAL.Browser
    ///         .WithRespectCrawlDelay(out CrawlDelay delay)
    ///         .GoTo("https://example.com/search?q=first")
    ///         .ToGPALObject();
    ///
    ///     // delay.Seconds is what example.com asks for, and delay.Site is example.com
    /// </code>
    /// </example>
    public class CrawlDelay
    {
        /// <summary>The host of the site last gone to, with its port when the address names one; null until the first visit</summary>
        public string Site { get; internal set; }

        /// <summary>The seconds that site's robots.txt asks for between visits; 0 when it asks for none, and until the first visit</summary>
        public double Seconds { get; internal set; }

        internal CrawlDelay()
        {
        }
    }
}
