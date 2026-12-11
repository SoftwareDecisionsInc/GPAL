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
using System.Drawing;
using GenerallyPositive.Application;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    public class OCRInterfaces
    {
        public interface IGPALOCR : IAllowOCRInput, IAllowOCRSettings, IAllowToGPALObject<IGPALOCR>
        { }

        public interface IAllowOCRInput
        {
            [Settings(Description = "A picture file to read: png, jpg, gif, bmp or tif, every page of a tif")]
            IAllowOCRSettings WithInput(GPALFile file);
            [Settings(Description = "A picture to read, such as a page GPAL.PDF drew")]
            IAllowOCRSettings WithInput(Bitmap image);
            [Settings(Description = "A browser element to read, as the page shows it")]
            IAllowOCRSettings WithInput(IGPALElement element);
            [Settings(Description = "An application element to read, as its window draws it, a hidden desktop included")]
            IAllowOCRSettings WithInput(IGPALAutomationElement element);
            [Settings(Description = "A part of the screen to read")]
            IAllowOCRSettings WithInput(ClientRectangle region);
        }

        public interface IAllowOCRSettings : IAllowOCRInput
        {
            [Settings(Description = "Text runs left to right in lines, or is a table read top to bottom into rows and cells")]
            IAllowOCRSettings WithScanDirection(OCRScanDirection direction);
            [Settings(Description = "The language of the text. English when not set")]
            IAllowOCRSettings WithLanguage(OCRLanguage language);
            [Settings(Description = "Which of Tesseract's engines reads the text")]
            IAllowOCRSettings WithEngineMode(EngineMode mode);
            [Settings(Description = "Only these characters can be read")]
            IAllowOCRSettings WithCharacterWhitelist(string characters);
            [Settings(Description = "Only read a standard set of characters, such as digits")]
            IAllowOCRSettings WithStandardWhitelist(OCRWhitelist whitelist);
            [Settings(Description = "The resolution the picture is read at, 70 to 600. 300 when not set")]
            IAllowOCRSettings WithDPI(int dpi);
            [Settings(Description = "How many more tries, each cleaning the picture further, when the read is unsure. 3 when not set")]
            IAllowOCRSettings WithRetryCount(int count);
            [Settings(Description = "How long one page may take before it is given up on. 30 seconds when not set")]
            IAllowOCRSettings WithTimeout(TimeSpan timeout);
            [Action(Description = "What was read as a table: a row per line, a cell per column")]
            IGPALOCR SaveTo(ref IGPALGrid<string> grid);
            [Action(Description = "What was read as plain text")]
            IGPALOCR SaveTo(ref string text);
            [Action(Description = "What was read, written to a text file")]
            IGPALOCR SaveTo(GPALFile file);
        }
    }
}
