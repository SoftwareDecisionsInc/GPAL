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
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using GenerallyPositive.Application;
using static GenerallyPositive.Enums;
using static GenerallyPositive.OCRInterfaces;

namespace GenerallyPositive
{
    /// <summary>
    /// Reads text from pictures for GPAL.OCR. The GPAL.OCR package provides one and registers it with
    /// <see cref="GPAL.RegisterOCRReader"/>; GPAL itself has none, so it carries no OCR library.
    /// </summary>
    public interface IOCRReader
    {
        /// <summary>Reads the text on a picture.</summary>
        /// <param name="image">The picture</param>
        /// <param name="settings">How to read it, and which try this is</param>
        /// <returns>The words and lines read, with how sure the reader is of them</returns>
        OCRResult ReadImage(Bitmap image, OCRReadSettings settings);

        /// <summary>Reads cells of a picture one by one, each as a single line of text, with one start of the reader for them all.</summary>
        /// <param name="image">The picture the cells are on, read as it is, or black and white when the settings' Attempt is above 0</param>
        /// <param name="cells">The cells, in the picture's pixels</param>
        /// <param name="settings">How to read them</param>
        /// <returns>The words read in each cell, in the order of the cells</returns>
        List<List<OCRWord>> ReadCells(Bitmap image, List<Rectangle> cells, OCRReadSettings settings);

        /// <summary>The file a language's trained data has to be in for the reader to read it.</summary>
        /// <param name="language">The language</param>
        /// <returns>The full path of that file</returns>
        string LanguageFile(OCRLanguage language);
    }

    /// <summary>
    /// How the reader is to read one picture.
    /// </summary>
    public class OCRReadSettings
    {
        /// <summary>The language of the text.</summary>
        public OCRLanguage Language { get; set; }

        /// <summary>Which of the reader's engines reads it.</summary>
        public EngineMode EngineMode { get; set; }

        /// <summary>The only characters that can be read; null or empty for any.</summary>
        public string Whitelist { get; set; }

        /// <summary>The resolution to read the text at.</summary>
        public int DPI { get; set; }

        /// <summary>The resolution the picture has, so the reader knows how much to scale it.</summary>
        public int SourceDPI { get; set; }

        /// <summary>
        /// Which try this is, from 0. Each try cleans the picture further: 0 grayscale, 1 black and white, 2 also
        /// straightened, 3 and on also larger.
        /// </summary>
        public int Attempt { get; set; }

        /// <summary>True when the text is a table, so the reader also hands back the black and white picture it read, for its ruled lines.</summary>
        public bool Table { get; set; }
    }

    /// <summary>
    /// A word the reader found, the box it sits in on the picture the reader read, and how sure it is of it.
    /// </summary>
    public class OCRWord
    {
        /// <summary>The word.</summary>
        public string Text { get; set; }

        /// <summary>Its box on the picture the reader read, which <see cref="OCRResult.Image"/> is.</summary>
        public RectangleF Box { get; set; }

        /// <summary>How sure the reader is of it, 0 to 100.</summary>
        public float Confidence { get; set; }
    }

    /// <summary>
    /// What the reader read off one picture.
    /// </summary>
    public class OCRResult : IDisposable
    {
        /// <summary>The words, each with its box.</summary>
        public List<OCRWord> Words { get; set; } = new List<OCRWord>();

        /// <summary>The text, a line at a time, in reading order.</summary>
        public List<string> Lines { get; set; } = new List<string>();

        /// <summary>How sure the reader is of the whole picture, 0 to 100.</summary>
        public float Confidence { get; set; }

        /// <summary>The black and white picture the words were read from, when the settings asked for a table; null otherwise.</summary>
        public Bitmap Image { get; set; }

        public void Dispose()
        {
            Image?.Dispose();
        }
    }

    internal class OCRSettings
    {
        // one of these is the input
        public GPALFile InputFile { get; set; }
        public Bitmap InputImage { get; set; }
        public IGPALElement InputElement { get; set; }
        public IGPALAutomationElement InputAutomationElement { get; set; }
        public ClientRectangle InputRegion { get; set; }

        public OCRScanDirection ScanDirection { get; set; } = OCRScanDirection.LeftRightTopBottom;
        public OCRLanguage Language { get; set; } = OCRLanguage.English;
        public EngineMode EngineMode { get; set; } = EngineMode.Default;
        public string Whitelist { get; set; }
        public int DPI { get; set; } = GPALOCRReader.DEFAULT_DPI;
        public int RetryCount { get; set; } = GPALOCRReader.DEFAULT_RETRIES;
        public TimeSpan Timeout { get; set; } = GPALOCRReader.DEFAULT_TIMEOUT;
    }

    /// <summary>
    /// Reads text from a picture file, a picture in memory, a browser or application element, or a part of the
    /// screen. The reading is done by the GPAL.OCR package, registered once at startup with GPALOCR.Register().
    /// <br/><br/>
    /// A read the reader is unsure of is tried again with the picture cleaned further each time, up to
    /// WithRetryCount more tries, and the surest read is kept. A picture file or a picture stored on its side or
    /// upside down, as scans often are, is turned the right way up first. Text comes back a line at a time; a
    /// table, with WithScanDirection(TopBottomLeftRight), comes back in rows and cells, from the form's ruled lines
    /// when it has them and from where the words sit when it does not. In a ruled table, a cell the page's read
    /// left empty but with a mark in it is read on its own: its own text when it has some, such as a small row
    /// number, or X for a check mark or an x in a box.<br/>
    /// Instantiated with GPAL.OCR
    /// </summary>
    /// <example>
    /// <code>
    /// IGPALGrid&lt;string&gt; rows = null;
    /// GPAL.OCR
    ///     .WithInput((GPALFile)@"C:\downloads\ptr-page1.gif")
    ///     .WithScanDirection(OCRScanDirection.TopBottomLeftRight)
    ///     .SaveTo(ref rows);
    /// </code>
    /// </example>
    public class GPALOCRReader : IGPALOCR, IAllowOCRInput, IAllowOCRSettings
    {
        /// <summary>The resolution text is read at when WithDPI is not called; Tesseract reads best near 300.</summary>
        internal const int DEFAULT_DPI = 300;

        /// <summary>How many more tries an unsure read gets when WithRetryCount is not called.</summary>
        internal const int DEFAULT_RETRIES = 3;

        /// <summary>How long a page may take when WithTimeout is not called.</summary>
        internal static readonly TimeSpan DEFAULT_TIMEOUT = TimeSpan.FromSeconds(30);

        private const int MIN_DPI = 70;
        private const int MAX_DPI = 600;
        private const int MAX_RETRIES = 10;

        // a screen is 96 DPI, the resolution a screen capture has
        private const int SCREEN_DPI = 96;

        // a page-shaped picture at least this wide, with no resolution of its own, is a scanned page
        private const int SCAN_WIDTH = 1000;

        // the width of a letter page, in inches
        private const float LETTER_WIDTH = 8.5f;

        // a scan that says it is this resolution or more is taken at its word; less is often a default
        private const int SURE_SCAN_DPI = 150;

        // a read this sure, 0 to 100, is not tried again
        private const float SURE = 80;

        // a word this sure, 0 to 100, counts toward the way a picture reads upright
        private const float SURE_WORD = 60;

        // the low resolution a picture is read at to find the way up; enough for print, quick to read
        private const int TURN_DPI = 150;

        // a cell read on its own is cropped this many pixels in from its lines, so the lines are not read as a 1 or a bar
        private const int CELL_INSET = 4;

        // a cell narrower or shorter than this many pixels, once cropped, is too small to hold a letter
        private const int MIN_CELL = 12;

        // the letters a mark in a box can be read as, which mean the box is marked
        private const string MARK_LETTERS = "xXvV";

        // the tries at figures: how many times their size on the page they are drawn, and whether the sheet is
        // read black and white or as it is
        private static readonly (int Scale, bool BlackAndWhite)[] FIGURES_TRIES = { (3, true), (2, false), (2, true) };

        // the white margin, in pixels, around each part drawn on a sheet
        private const int SHEET_MARGIN = 20;

        // the most parts drawn on one sheet
        private const int SHEET_PARTS = 40;

        // the fewest letters, in sure flat words, a turn has to read before the picture is turned that way
        private const int MIN_TURN_LETTERS = 20;

        // a read less sure than this is reported, since its text is likely to have mistakes
        private const float UNSURE = 60;

        internal OCRSettings OCRSettings { get; set; }

        internal GPALOCRReader()
        {
            OCRSettings = new OCRSettings();
        }

        public IGPALOCR ToGPALObject()
        {
            return this;
        }

        /// <summary>
        /// A picture file to read: png, jpg, gif, bmp or tif. Every page of a tif is read, one after another. A PDF
        /// is drawn to pictures with GPAL.PDF first.
        /// </summary>
        /// <param name="file">The picture file</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithInput(GPALFile file)
        {
            ClearInput();
            OCRSettings.InputFile = file;
            return this;
        }

        /// <summary>
        /// A picture to read, such as a page GPAL.PDF drew. Its resolution tells how much to scale it to WithDPI.
        /// </summary>
        /// <param name="image">The picture</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithInput(Bitmap image)
        {
            ClearInput();
            OCRSettings.InputImage = image;
            return this;
        }

        /// <summary>
        /// A browser element to read, as the page shows it. A headless browser, one on a hidden desktop, or one set
        /// to search images in the page is captured from its page; a browser on the screen is captured from the
        /// screen, so the element has to be in view.
        /// </summary>
        /// <param name="element">The element</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithInput(IGPALElement element)
        {
            ClearInput();
            OCRSettings.InputElement = element;
            return this;
        }

        /// <summary>
        /// An application element to read, as its window draws it. The window draws itself into the capture, so an
        /// application on a hidden desktop, or one covered by another window, is read too.
        /// </summary>
        /// <param name="element">The element</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithInput(IGPALAutomationElement element)
        {
            ClearInput();
            OCRSettings.InputAutomationElement = element;
            return this;
        }

        /// <summary>
        /// A part of the screen to read, in screen pixels from the screen's top left.
        /// </summary>
        /// <param name="region">The part of the screen</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithInput(ClientRectangle region)
        {
            ClearInput();
            OCRSettings.InputRegion = region;
            return this;
        }

        /// <summary>
        /// How the text is laid out. LeftRightTopBottom, when not called, reads text a line at a time.
        /// TopBottomLeftRight reads a table into rows and cells. RightLeftTopBottom gives each line's words from
        /// right to left, and BottomTopLeftRight gives a table's rows from the bottom of the page up.
        /// </summary>
        /// <param name="direction">The scan direction</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithScanDirection(OCRScanDirection direction)
        {
            OCRSettings.ScanDirection = direction;
            return this;
        }

        /// <summary>
        /// The language of the text. English when not called. English ships with the package; another language
        /// needs its trained data file beside the program, and reading says which file and where when it is not.
        /// </summary>
        /// <param name="language">The language</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithLanguage(OCRLanguage language)
        {
            OCRSettings.Language = language;
            return this;
        }

        /// <summary>
        /// Which of Tesseract's engines reads the text. Default, when not called, lets Tesseract pick. LstmOnly is
        /// the newer engine, most accurate on clean print; TesseractOnly is the older one, which sometimes does
        /// better on a poor scan.
        /// </summary>
        /// <param name="mode">The engine</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithEngineMode(EngineMode mode)
        {
            OCRSettings.EngineMode = mode;
            return this;
        }

        /// <summary>
        /// The only characters that can be read, so a 0 is not read as an O in a column of numbers. Not called,
        /// any character can be read.
        /// </summary>
        /// <param name="characters">The characters</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithCharacterWhitelist(string characters)
        {
            OCRSettings.Whitelist = characters;
            return this;
        }

        /// <summary>
        /// The only characters that can be read, from a standard set: digits, letters, both, punctuation, or a
        /// language's letters with its accents. A language's Numeric set is the digits with the period, comma and
        /// minus that numbers are written with.
        /// </summary>
        /// <param name="whitelist">The set</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithStandardWhitelist(OCRWhitelist whitelist)
        {
            OCRSettings.Whitelist = WhitelistFor(whitelist);
            return this;
        }

        /// <summary>
        /// The resolution the picture is read at, from 70 to 600. 300 when not called, which is where Tesseract
        /// reads best. A picture is scaled from its own resolution to this one, so a screen capture, 96 DPI, is
        /// enlarged about three times and a 600 DPI scan is halved. A scanned page that does not say its resolution,
        /// as a gif cannot, is taken to be a letter page across its width. A value outside the range is set to the
        /// nearest end of it.
        /// </summary>
        /// <param name="dpi">Dots per inch</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithDPI(int dpi)
        {
            OCRSettings.DPI = Math.Max(MIN_DPI, Math.Min(MAX_DPI, dpi));

            if (OCRSettings.DPI != dpi)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A DPI of [{dpi}] is outside 70 to 600, so [{OCRSettings.DPI}] is used", this, GPALObjectType.Other);

            return this;
        }

        /// <summary>
        /// How many more tries a read gets when the reader is unsure of it, from 0 to 10. 3 when not called. Each
        /// try cleans the picture further: black and white, then straightened, then larger. A part of the screen
        /// or an element is captured again for each try, in case it was still drawing. The surest read is kept.
        /// A value outside the range is set to the nearest end of it.
        /// </summary>
        /// <param name="count">The number of tries after the first</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithRetryCount(int count)
        {
            OCRSettings.RetryCount = Math.Max(0, Math.Min(MAX_RETRIES, count));

            if (OCRSettings.RetryCount != count)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A retry count of [{count}] is outside 0 to 10, so [{OCRSettings.RetryCount}] is used", this, GPALObjectType.Other);

            return this;
        }

        /// <summary>
        /// How long one page may take, all its tries together, with the reads that find which way is up and that
        /// read a table's marked cells. 30 seconds when not called. A page that takes longer is given up on with a
        /// warning that names it, keeping the surest read it finished, and the reading goes on with the next page. Timeout.InfiniteTimeSpan waits as long as a page takes; a time of zero or less, or
        /// longer than about 24 days, is set to the 30 seconds.
        /// </summary>
        /// <param name="timeout">The time a page may take</param>
        /// <returns>Fluent interface to set how it is read and save what is read</returns>
        public IAllowOCRSettings WithTimeout(TimeSpan timeout)
        {
            // a wait can be no longer than int.MaxValue milliseconds, about 24 days
            bool usable = System.Threading.Timeout.InfiniteTimeSpan == timeout
                || (TimeSpan.Zero < timeout && timeout <= TimeSpan.FromMilliseconds(int.MaxValue));

            OCRSettings.Timeout = true == usable ? timeout : DEFAULT_TIMEOUT;

            if (false == usable)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A timeout of [{timeout}] is not a time a page can take, so [{DEFAULT_TIMEOUT.TotalSeconds}] seconds is used", this, GPALObjectType.Other);

            return this;
        }

        /// <summary>
        /// What was read, as rows and cells. Text read a line at a time gives a row per line, one cell each. A
        /// table gives a row per table row and a cell per column, so an empty cell stays an empty string in its
        /// own column; text above or below the table comes as rows of its own. In a ruled table a cell the page's
        /// read left empty but with a mark in it is read on its own: its own text when it has some, or X for a check
        /// mark or an x in a box.<br/>
        /// A grid passed in keeps what it has and gets these rows added to it; null gets a new grid, empty when the
        /// page was read and has no text. When nothing could be read, for want of the reader, its language or the
        /// input, or because every page ran out of time or failed, the grid is left as it is, so null stays null.
        /// </summary>
        /// <param name="grid">Receives the rows</param>
        /// <returns>The OCR object</returns>
        public IGPALOCR SaveTo(ref IGPALGrid<string> grid)
        {
            List<List<string>> rows = ReadRows();

            if (null != rows)
            {
                IGPALGrid<string> read = GPAL.Grid.ToGPALObject();

                foreach (List<string> row in rows)
                    read.AddRow(row);

                if (null == grid)
                    grid = read;
                else
                    grid.Add(read);
            }

            return this;
        }

        /// <summary>
        /// What was read, as plain text a line at a time; a table's cells are separated by tabs. A string passed in
        /// keeps what it has and gets this text added after it. A blank page and a page that could not be read both
        /// add nothing; SaveTo a grid tells them apart.
        /// </summary>
        /// <param name="text">Receives the text</param>
        /// <returns>The OCR object</returns>
        public IGPALOCR SaveTo(ref string text)
        {
            string read = string.Join(Environment.NewLine, (ReadRows() ?? new List<List<string>>()).Select(row => string.Join("\t", row)));

            if (true == string.IsNullOrEmpty(text))
                text = read;
            else if (0 < read.Length)
                text = text + Environment.NewLine + read;

            return this;
        }

        /// <summary>
        /// What was read, written to a text file a line at a time, a table's cells separated by tabs. The file is
        /// written over; when nothing could be read, for want of the reader, its language or the input, or because
        /// every page ran out of time or failed, the file is left as it is.
        /// </summary>
        /// <param name="file">The text file to write</param>
        /// <returns>The OCR object</returns>
        public IGPALOCR SaveTo(GPALFile file)
        {
            if (true == string.IsNullOrEmpty(file?.Filename))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said where to write what is read. Pass SaveTo the text file to write", this, GPALObjectType.Other);
            else
            {
                List<List<string>> rows = ReadRows();

                if (null != rows)
                {
                    try
                    {
                        FileHelper.EnsureFolderFor(file.Filename);
                        File.WriteAllLines(file.Filename, rows.Select(row => string.Join("\t", row)));
                    }
                    catch (Exception ex)
                    {
                        GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{file.Filename}] could not be written", this, GPALObjectType.Other, ex);
                    }
                }
            }

            return this;
        }

        /// <summary>
        /// A page to read: how to get its picture, which a screen input takes again for each try, and its name
        /// for messages.
        /// </summary>
        private class OCRPage
        {
            public string Name { get; set; }
            public Func<Bitmap> Capture { get; set; }
            public bool CaptureEachTry { get; set; }
        }

        /// <summary>
        /// Reads every page of the input and lays each out as rows, a page's rows after the page before it.
        /// </summary>
        /// <returns>The rows; null when there was no reader, no trained data for the language, no input to read, or
        /// no page that was read and laid out in rows</returns>
        private List<List<string>> ReadRows()
        {
            List<List<string>> retVal = null;
            IOCRReader reader = GPAL.OCRReader;

            if (null == reader)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Reading text from a picture needs the GPAL.OCR package, added and registered with GPALOCR.Register() at startup", this, GPALObjectType.Other);
            else if (false == File.Exists(reader.LanguageFile(OCRSettings.Language)))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Reading [{OCRSettings.Language}] needs Tesseract's trained data for it at [{reader.LanguageFile(OCRSettings.Language)}]. The files are at https://github.com/tesseract-ocr/tessdata", this, GPALObjectType.Other);
            else
            {
                List<OCRPage> pages = PagesToRead();
                int words = 0;
                int pagesRead = 0;

                if (0 < pages.Count)
                {
                    retVal = new List<List<string>>();

                    foreach (OCRPage page in pages)
                    {
                        // the page's time, shared by finding its way up, its tries and reading its marked cells
                        System.Diagnostics.Stopwatch spent = System.Diagnostics.Stopwatch.StartNew();

                        using (OCRResult best = ReadPage(reader, page, spent, out int tries))
                            if (null != best)
                            {
                                // a page counts as read once its rows are laid out, so one that fails is not taken
                                // for a blank page
                                try
                                {
                                    retVal.AddRange(LayOutRows(reader, best, page.Name, spent));
                                    pagesRead++;
                                    words += best.Words.Count;
                                }
                                catch (Exception ex)
                                {
                                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{page.Name}] could not be laid out in rows", this, GPALObjectType.Other, ex);
                                }

                                if (best.Confidence < UNSURE)
                                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{page.Name}] was read at [{best.Confidence:F0}]% confidence after [{tries}] tries, so its text may have mistakes", this, GPALObjectType.Other);
                            }
                    }

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Read [{words}] words in [{retVal.Count}] rows from [{pagesRead}] of [{pages.Count}] pictures", this, GPALObjectType.Other);

                    // no page finished a read, each having run out of time or failed, so nothing was read
                    if (0 == pagesRead)
                        retVal = null;
                }
            }

            return retVal;
        }

        /// <summary>
        /// Reads one page, trying again with the picture cleaned further while the reader is unsure, and keeps
        /// the surest read.
        /// </summary>
        /// <param name="reader">The registered reader</param>
        /// <param name="page">The page</param>
        /// <param name="spent">The page's time so far</param>
        /// <param name="tries">Receives how many tries were read</param>
        /// <returns>The surest read, or null when no try finished</returns>
        private OCRResult ReadPage(IOCRReader reader, OCRPage page, System.Diagnostics.Stopwatch spent, out int tries)
        {
            OCRResult retVal = null;
            bool table = OCRScanDirection.TopBottomLeftRight == OCRSettings.ScanDirection || OCRScanDirection.BottomTopLeftRight == OCRSettings.ScanDirection;
            Bitmap picture = null;
            bool inTime = true;
            bool done = false;

            tries = 0;

            try
            {
                for (int attempt = 0; attempt <= OCRSettings.RetryCount && false == done; attempt++)
                {
                    if (null == picture || true == page.CaptureEachTry)
                    {
                        picture?.Dispose();
                        picture = page.Capture();

                        // a capture of the screen is upright; a scan or a picture file may not be
                        if (null != picture && false == page.CaptureEachTry)
                            inTime = TurnUpright(reader, picture, page.Name, spent);
                    }

                    // a page out of time while finding its way up has been said to be, so no try is read
                    if (null == picture || false == inTime)
                        done = true;
                    else
                    {
                        OCRReadSettings settings = new OCRReadSettings
                        {
                            Language = OCRSettings.Language,
                            EngineMode = OCRSettings.EngineMode,
                            Whitelist = OCRSettings.Whitelist,
                            DPI = OCRSettings.DPI,
                            SourceDPI = SourceDpiOf(picture, page.CaptureEachTry),
                            Attempt = attempt,
                            Table = table
                        };
                        // the page's time is shared by its tries, so each gets what the ones before it left
                        OCRResult result = true == HasTimeLeft(spent)
                            ? ReadWithin(reader, picture, settings, page.Name, TimeLeft(spent))
                            : TimedOut(page.Name);

                        tries += null == result ? 0 : 1;

                        if (null == result)
                            done = true;
                        else if (null == retVal || result.Confidence > retVal.Confidence)
                        {
                            retVal?.Dispose();
                            retVal = result;
                        }
                        else
                            result.Dispose();

                        done = done || SURE <= retVal?.Confidence;
                    }
                }
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{page.Name}] could not be read", this, GPALObjectType.Other, ex);
            }
            finally
            {
                picture?.Dispose();
            }

            return retVal;
        }

        /// <summary>
        /// Reads the ruled cells the page's read left empty but that have a mark in them, all at once and within
        /// the page's time: small print the page's read missed, such as a row number, comes back as its text, and
        /// an x, a v, a check or strokes with no letter or digit come back as X. A cell too small to hold a letter,
        /// or every cell once the page is out of time, is X.
        /// </summary>
        /// <param name="reader">The registered reader</param>
        /// <param name="page">The cleaned picture the page was read from</param>
        /// <param name="cells">The cells, from line to line</param>
        /// <param name="name">The page's name for messages</param>
        /// <param name="spent">The page's time so far</param>
        /// <returns>Each cell's text, or X, in the order of the cells</returns>
        private List<string> ReadCells(IOCRReader reader, Bitmap page, List<RectangleF> cells, string name, System.Diagnostics.Stopwatch spent)
        {
            List<string> retVal = cells.Select(cell => TextLayout.MARK).ToList();

            // in from the lines by a pixel every 75 DPI, so a line's edge at a high resolution is not read as a 1
            int inset = Math.Max(CELL_INSET, (int)Math.Round(page.HorizontalResolution / 75));
            List<Rectangle> insides = cells.Select(cell => Rectangle.FromLTRB((int)cell.Left + inset, (int)cell.Top + inset, (int)cell.Right - inset, (int)cell.Bottom - inset)).ToList();
            List<int> readable = Enumerable.Range(0, cells.Count).Where(at => MIN_CELL <= insides[at].Width && MIN_CELL <= insides[at].Height).ToList();
            OCRReadSettings settings = new OCRReadSettings
            {
                Language = OCRSettings.Language,
                EngineMode = OCRSettings.EngineMode,
                Whitelist = OCRSettings.Whitelist,
                DPI = OCRSettings.DPI,
                SourceDPI = OCRSettings.DPI
            };

            if (0 < readable.Count && true == HasTimeLeft(spent))
            {
                List<Rectangle> asked = readable.Select(at => insides[at]).ToList();
                Bitmap copy = CopyBitmap(page);
                List<List<OCRWord>> read = Within(() =>
                {
                    using (copy)
                        return reader.ReadCells(copy, asked, settings);
                }, name, TimeLeft(spent), late => { });

                if (null != read)
                    for (int at = 0; at < readable.Count; at++)
                    {
                        string text = string.Join(" ", read[at].Where(word => SURE_WORD <= word.Confidence).Select(word => word.Text)).Trim();
                        string letters = new string(text.Where(char.IsLetterOrDigit).ToArray());

                        // a mark can read as an x or a v, alone or doubled, or as strokes with no letter in them
                        if (0 < letters.Length && false == letters.All(letter => 0 <= MARK_LETTERS.IndexOf(letter)))
                            retVal[readable[at]] = text;
                    }
            }
            else if (0 < readable.Count)
                TimedOut(name);

            return retVal;
        }

        /// <summary>
        /// Reads cells of figures again, such as dates and amounts, all at once and within the page's time. They
        /// are drawn larger on a sheet of their own and read twice allowing nothing but figures: by Tesseract's
        /// LSTM engine, which reads the marks between figures well but can take one figure for another that looks
        /// like it, a 9 for an 8, and by its character engine, which tells figures apart but can take a slash for
        /// a 1. Where the two reads line up, a cell takes the figures the character engine read and the marks the
        /// LSTM engine read. The cells whose reads do not line up are tried again, drawn at another size or
        /// cleaned another way, as FIGURES_TRIES gives; a cell no try settles is null, and keeps the page's read.
        /// </summary>
        /// <param name="reader">The registered reader</param>
        /// <param name="page">The cleaned picture the page was read from</param>
        /// <param name="boxes">The box around each cell's figures</param>
        /// <param name="name">The page's name for messages</param>
        /// <param name="spent">The page's time so far</param>
        /// <returns>Each cell's figures, or null, in the order of the boxes</returns>
        private List<string> ReadFigures(IOCRReader reader, Bitmap page, List<RectangleF> boxes, string name, System.Diagnostics.Stopwatch spent)
        {
            List<string> retVal = boxes.Select(box => (string)null).ToList();
            List<Rectangle> parts = boxes.Select(Rectangle.Round).ToList();
            List<int> readable = Enumerable.Range(0, parts.Count).Where(at => MIN_CELL <= parts[at].Width && MIN_CELL <= parts[at].Height).ToList();
            string whitelist = FiguresWhitelist();

            // figures the whitelist leaves no character of are not read again; a sheet that cannot be read, out of
            // time or with an engine that cannot read, ends the tries
            for (int attempt = 0; attempt < FIGURES_TRIES.Length && 0 < readable.Count && 0 < whitelist.Length; attempt++)
            {
                bool stopped = false;

                // SHEET_PARTS cells a sheet, so a page of many figures does not make one sheet too large to draw
                for (int first = 0; first < readable.Count && false == stopped; first += SHEET_PARTS)
                {
                    List<int> batch = readable.Skip(first).Take(SHEET_PARTS).ToList();

                    try
                    {
                        using (Bitmap sheet = PackCellsOnSheet(page, batch.Select(at => parts[at]).ToList(), FIGURES_TRIES[attempt].Scale, out List<Rectangle> placed))
                        {
                            // the character engine first, since the trained data may not have it, and then the
                            // LSTM engine's read would be for nothing
                            List<List<OCRWord>> figures = ReadSheet(reader, sheet, placed, whitelist, EngineMode.TesseractOnly, FIGURES_TRIES[attempt], name, spent);
                            List<List<OCRWord>> shapes = null == figures ? null : ReadSheet(reader, sheet, placed, whitelist, EngineMode.LstmOnly, FIGURES_TRIES[attempt], name, spent);

                            stopped = null == shapes;

                            for (int at = 0; at < batch.Count && false == stopped; at++)
                                retVal[batch[at]] = AgreedReading(string.Join(" ", shapes[at].Select(word => word.Text)), string.Concat(figures[at].Select(word => word.Text)));
                        }
                    }
                    catch (Exception ex)
                    {
                        stopped = true;
                        GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"The figures on [{name}] could not be read again, so they keep the page's read", this, GPALObjectType.Other, ex);
                    }
                }

                readable = true == stopped ? new List<int>() : readable.Where(at => null == retVal[at]).ToList();
            }

            return retVal;
        }

        /// <summary>
        /// Reads the parts of a sheet of figures with one of Tesseract's engines, within the page's time.
        /// </summary>
        /// <param name="reader">The registered reader</param>
        /// <param name="sheet">The sheet</param>
        /// <param name="placed">Where each part is on the sheet</param>
        /// <param name="whitelist">The only characters to read</param>
        /// <param name="engine">The engine</param>
        /// <param name="attempt">How large the parts are drawn, and whether the sheet is read black and white</param>
        /// <param name="name">The page's name for messages</param>
        /// <param name="spent">The page's time so far</param>
        /// <returns>The words read in each part, or null when the page is out of time or the engine could not read</returns>
        private List<List<OCRWord>> ReadSheet(IOCRReader reader, Bitmap sheet, List<Rectangle> placed, string whitelist, EngineMode engine, (int Scale, bool BlackAndWhite) attempt, string name, System.Diagnostics.Stopwatch spent)
        {
            List<List<OCRWord>> retVal = null;
            OCRReadSettings settings = new OCRReadSettings
            {
                Language = OCRSettings.Language,
                EngineMode = engine,
                Whitelist = whitelist,
                DPI = attempt.Scale * OCRSettings.DPI,
                SourceDPI = attempt.Scale * OCRSettings.DPI,
                Attempt = true == attempt.BlackAndWhite ? 1 : 0
            };

            if (true == HasTimeLeft(spent))
            {
                try
                {
                    Bitmap copy = CopyBitmap(sheet);

                    retVal = Within(() =>
                    {
                        using (copy)
                            return reader.ReadCells(copy, placed, settings);
                    }, name, TimeLeft(spent), late => { });
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"The figures on [{name}] could not be read again with Tesseract's [{engine}] engine, so they keep the page's read", this, GPALObjectType.Other, ex);
                }
            }
            else
                TimedOut(name);

            return retVal;
        }

        /// <summary>
        /// Puts together the LSTM engine's read of a cell of figures and the character engine's. Where they read
        /// the same number of characters, spaces aside, each place takes the character both read; or, where they
        /// differ, the character engine's figure over the LSTM engine's, or the LSTM engine's mark where the
        /// character engine read a 1. The spaces are where the LSTM engine read them. A ruled line at the cell's
        /// edge can reach the character engine's read as one more 1 at either end. When that read is exactly the
        /// LSTM engine's read with a 1 more at one end, the two agree on every other character, so the cell is the
        /// LSTM engine's read. Figures against figures always line up, so anything short of that exact match could
        /// be a dropped figure or the wrong end, and is not taken.
        /// </summary>
        /// <param name="shapes">The LSTM engine's read, its words apart</param>
        /// <param name="figures">The character engine's read</param>
        /// <returns>The cell's figures, or null when the reads differ any other way or are empty</returns>
        private static string AgreedReading(string shapes, string figures)
        {
            string bare = figures.Replace(" ", "");
            string read = shapes.Replace(" ", "");
            string retVal = MergedReading(shapes, bare);

            if (null == retVal && 0 < read.Length && bare.Length == read.Length + 1 && (bare == read + "1" || bare == "1" + read))
                retVal = shapes;

            return retVal;
        }

        /// <summary>
        /// Puts the two reads together place by place, as <see cref="AgreedReading"/> describes.
        /// </summary>
        /// <param name="shapes">The LSTM engine's read, its words apart</param>
        /// <param name="bare">The character engine's read, its spaces taken out</param>
        /// <returns>The cell's figures, or null when the reads differ or are empty</returns>
        private static string MergedReading(string shapes, string bare)
        {
            char[] agreed = shapes.ToCharArray();
            bool agree = 0 < bare.Length && shapes.Replace(" ", "").Length == bare.Length;
            int next = 0;

            for (int at = 0; at < agreed.Length && true == agree; at++)
                if (' ' != shapes[at])
                {
                    char figure = bare[next++];

                    if (true == char.IsDigit(shapes[at]) && true == char.IsDigit(figure))
                        agreed[at] = figure;
                    else
                        agree = shapes[at] == figure || (false == char.IsDigit(shapes[at]) && '1' == figure);
                }

            return true == agree ? new string(agreed) : null;
        }

        /// <summary>
        /// A white sheet with parts of a picture drawn on it one under another, each larger by the scale given
        /// with a white margin around it, so they are read larger in one go.
        /// </summary>
        /// <param name="picture">The picture</param>
        /// <param name="parts">The parts of the picture</param>
        /// <param name="scale">How many times its size each part is drawn</param>
        /// <param name="placed">Receives where each part is on the sheet, its margin included</param>
        /// <returns>The sheet</returns>
        private static Bitmap PackCellsOnSheet(Bitmap picture, List<Rectangle> parts, int scale, out List<Rectangle> placed)
        {
            int width = parts.Max(part => part.Width) * scale + 2 * SHEET_MARGIN;
            int height = parts.Sum(part => part.Height * scale + 2 * SHEET_MARGIN);
            Bitmap retVal = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            int top = 0;

            placed = new List<Rectangle>();

            using (Graphics graphics = Graphics.FromImage(retVal))
            {
                graphics.Clear(Color.White);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;

                foreach (Rectangle part in parts)
                {
                    graphics.DrawImage(picture, new Rectangle(SHEET_MARGIN, top + SHEET_MARGIN, part.Width * scale, part.Height * scale), part, GraphicsUnit.Pixel);
                    placed.Add(new Rectangle(0, top, part.Width * scale + 2 * SHEET_MARGIN, part.Height * scale + 2 * SHEET_MARGIN));
                    top += part.Height * scale + 2 * SHEET_MARGIN;
                }
            }

            return retVal;
        }

        /// <summary>
        /// The characters a cell of figures is read again with: the figures, less any WithCharacterWhitelist or
        /// WithStandardWhitelist leaves out.
        /// </summary>
        private string FiguresWhitelist()
        {
            return true == string.IsNullOrEmpty(OCRSettings.Whitelist)
                ? TextLayout.FIGURES
                : new string(TextLayout.FIGURES.Where(letter => 0 <= OCRSettings.Whitelist.IndexOf(letter)).ToArray());
        }

        /// <summary>
        /// Turns a picture the right way up. A scan or a picture file can be stored on its side or upside down,
        /// and Tesseract only reads text that is upright. A copy at a low resolution is read as it stands, and it
        /// stays as it is when Tesseract is sure of that read and over half its letters are in sure words lying
        /// flat. Otherwise the copy is read turned a quarter, a half and three quarters too, and the picture is
        /// turned the way that read the most letters, not figures, in sure flat words of three letters or more,
        /// when that is at least MIN_TURN_LETTERS; with fewer, the evidence is too thin and the picture stays.
        /// </summary>
        /// <param name="reader">The registered reader</param>
        /// <param name="picture">The picture, turned in place</param>
        /// <param name="name">The page's name for messages</param>
        /// <param name="spent">The page's time so far, which these reads share with its tries</param>
        /// <returns>True when the page still has time; false when it ran out, which has been said</returns>
        private bool TurnUpright(IOCRReader reader, Bitmap picture, string name, System.Diagnostics.Stopwatch spent)
        {
            RotateFlipType[] turns = { RotateFlipType.RotateNoneFlipNone, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate270FlipNone };
            RotateFlipType best = RotateFlipType.RotateNoneFlipNone;
            int bestLetters = 0;
            bool upright = false;
            bool inTime = true;
            int sourceDpi = SourceDpiOf(picture, false);
            float scale = Math.Min(1f, (float)TURN_DPI / Math.Max(1, sourceDpi));

            for (int turn = 0; turn < turns.Length && false == upright && true == inTime; turn++)
                using (Bitmap copy = ScaleImage(picture, scale))
                {
                    copy.RotateFlip(turns[turn]);

                    OCRReadSettings settings = new OCRReadSettings
                    {
                        Language = OCRSettings.Language,
                        EngineMode = OCRSettings.EngineMode,
                        DPI = TURN_DPI,
                        SourceDPI = (int)Math.Round(sourceDpi * scale),
                        Attempt = 0,
                        Table = false
                    };

                    using (OCRResult read = true == HasTimeLeft(spent)
                        ? ReadWithin(reader, copy, settings, name, TimeLeft(spent))
                        : TimedOut(name))
                    {
                        inTime = null != read;

                        // the letters of words lying flat, wider than tall, of three letters or more, that Tesseract is
                        // sure of. Tesseract reads text on its side too, but its words then stand on end; figures do not
                        // count, since a form's column headings printed on their side, such as dollar ranges, lie flat
                        // when the page is turned the wrong way
                        int letters = null == read
                            ? 0
                            : read.Words.Where(word => SURE_WORD <= word.Confidence && word.Box.Width > word.Box.Height && 3 <= word.Text.Count(char.IsLetter)).Sum(word => word.Text.Count(char.IsLetter));

                        if (letters > bestLetters)
                        {
                            best = turns[turn];
                            bestLetters = letters;
                        }

                        // as it stands, sure, and its words lying flat: no need to try it turned
                        upright = 0 == turn && SURE <= read?.Confidence && letters * 2 > read.Words.Sum(word => word.Text.Count(char.IsLetter));
                    }
                }

            if (true == inTime && RotateFlipType.RotateNoneFlipNone != best && MIN_TURN_LETTERS <= bestLetters)
            {
                picture.RotateFlip(best);
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"[{name}] was turned [{90 * Array.IndexOf(turns, best)}] degrees, the way its text reads", this, GPALObjectType.Other);
            }

            return inTime;
        }

        /// <summary>
        /// A copy of a picture made smaller, keeping its resolution in step, so a read at a low resolution does
        /// not handle the whole picture.
        /// </summary>
        private static Bitmap ScaleImage(Bitmap picture, float scale)
        {
            int width = Math.Max(1, (int)Math.Round(picture.Width * scale));
            int height = Math.Max(1, (int)Math.Round(picture.Height * scale));
            Bitmap retVal = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            using (Graphics graphics = Graphics.FromImage(retVal))
            {
                graphics.Clear(Color.White);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(picture, new Rectangle(0, 0, width, height));
            }

            retVal.SetResolution(picture.HorizontalResolution * scale, picture.VerticalResolution * scale);

            return retVal;
        }

        /// <summary>
        /// Runs one read, giving up on it when it takes longer than WithTimeout. A read given up on is left to
        /// finish on its own and what it read is thrown away.
        /// </summary>
        /// <returns>What was read, or null when the read took too long</returns>
        private OCRResult ReadWithin(IOCRReader reader, Bitmap picture, OCRReadSettings settings, string name, TimeSpan left)
        {
            Bitmap copy = CopyBitmap(picture);

            return Within(() =>
            {
                using (copy)
                    return reader.ReadImage(copy, settings);
            }, name, left, late => late?.Dispose());
        }

        /// <summary>
        /// Runs a read on its own thread, giving up on it when it takes longer than the time left. A read given up
        /// on is left to finish on its own; what it read is handed to <paramref name="discard"/>, and an exception
        /// it throws is observed and dropped.
        /// </summary>
        /// <returns>What was read, or null when the time ran out</returns>
        private T Within<T>(Func<T> read, string name, TimeSpan left, Action<T> discard) where T : class
        {
            T retVal = null;
            Task<T> reading = Task.Run(read);

            if (true == reading.Wait(left))
                retVal = reading.Result;
            else
            {
                reading.ContinueWith(late => discard(late.Result), TaskContinuationOptions.OnlyOnRanToCompletion);
                reading.ContinueWith(late => late.Exception, TaskContinuationOptions.OnlyOnFaulted);
                TimedOut(name);
            }

            return retVal;
        }

        /// <summary>
        /// Whether the page has time left.
        /// </summary>
        private bool HasTimeLeft(System.Diagnostics.Stopwatch spent)
        {
            return System.Threading.Timeout.InfiniteTimeSpan == OCRSettings.Timeout || spent.Elapsed < OCRSettings.Timeout;
        }

        /// <summary>
        /// The time the page has left, or no limit.
        /// </summary>
        private TimeSpan TimeLeft(System.Diagnostics.Stopwatch spent)
        {
            // never below zero, which a wait would refuse, since the clock runs on between a check and a wait
            return System.Threading.Timeout.InfiniteTimeSpan == OCRSettings.Timeout
                ? OCRSettings.Timeout
                : TimeSpan.FromTicks(Math.Max(0, (OCRSettings.Timeout - spent.Elapsed).Ticks));
        }

        /// <summary>
        /// Says a page ran out of its time.
        /// </summary>
        /// <returns>null, the read a page out of time gives</returns>
        private OCRResult TimedOut(string name)
        {
            GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{name}] took longer than [{OCRSettings.Timeout.TotalSeconds}] seconds to read, so it was given up on", this, GPALObjectType.Other);

            return null;
        }

        /// <summary>
        /// Lays a read out as rows: a row per line for text, rows and cells for a table, in the order the scan
        /// direction gives them.
        /// </summary>
        private List<List<string>> LayOutRows(IOCRReader reader, OCRResult read, string name, System.Diagnostics.Stopwatch spent)
        {
            List<List<string>> retVal;

            switch (OCRSettings.ScanDirection)
            {
                case OCRScanDirection.TopBottomLeftRight:
                case OCRScanDirection.BottomTopLeftRight:
                    retVal = TextLayout.ToRows(
                        read.Words.Select(word => new PageWord { Text = word.Text, Box = word.Box }).ToList(),
                        null == read.Image ? null : RuledLines.FindRuledGrid(read.Image),
                        cells => ReadCells(reader, read.Image, cells, name, spent),
                        boxes => ReadFigures(reader, read.Image, boxes, name, spent));

                    if (OCRScanDirection.BottomTopLeftRight == OCRSettings.ScanDirection)
                        retVal.Reverse();
                    break;
                case OCRScanDirection.RightLeftTopBottom:
                    retVal = read.Lines.Select(line => new List<string> { string.Join(" ", line.Split(' ').Reverse()) }).ToList();
                    break;
                default:
                    retVal = read.Lines.Select(line => new List<string> { line }).ToList();
                    break;
            }

            return retVal;
        }

        /// <summary>
        /// The pages the input gives: each page of a picture file, the picture given, or one capture of an element
        /// or a part of the screen, with an error when there is no input or it cannot be read.
        /// </summary>
        private List<OCRPage> PagesToRead()
        {
            List<OCRPage> retVal = new List<OCRPage>();
            string path = OCRSettings.InputFile?.Filename;

            if (null != OCRSettings.InputImage)
                retVal.Add(new OCRPage { Name = "the picture", Capture = () => CopyBitmap(OCRSettings.InputImage) });
            else if (null != OCRSettings.InputElement)
                retVal.Add(new OCRPage { Name = "the element", Capture = () => CaptureElement(OCRSettings.InputElement), CaptureEachTry = true });
            else if (null != OCRSettings.InputAutomationElement)
                retVal.Add(new OCRPage { Name = "the application element", Capture = () => CaptureAutomationElement(OCRSettings.InputAutomationElement), CaptureEachTry = true });
            else if (null != OCRSettings.InputRegion)
                retVal.Add(new OCRPage { Name = "the screen", Capture = () => CaptureScreen(ToRectangle(OCRSettings.InputRegion)), CaptureEachTry = true });
            else if (true == string.IsNullOrEmpty(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said what to read. Use .WithInput first", this, GPALObjectType.Other);
            else if (false == File.Exists(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"There is no file at [{path}]", this, GPALObjectType.Other);
            else if (".pdf" == Path.GetExtension(path).ToLowerInvariant())
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{path}] is a PDF. Draw its pages to pictures with GPAL.PDF's SaveTo(ref Bitmap) or SaveTo(GPALFile), then read those", this, GPALObjectType.Other);
            else
            {
                try
                {
                    using (System.Drawing.Image picture = System.Drawing.Image.FromFile(path))
                    {
                        int count = picture.FrameDimensionsList.Contains(FrameDimension.Page.Guid) ? picture.GetFrameCount(FrameDimension.Page) : 1;

                        for (int frame = 0; frame < count; frame++)
                        {
                            int pageIndex = frame;
                            retVal.Add(new OCRPage
                            {
                                Name = 1 == count ? path : $"{path} page {pageIndex + 1}",
                                Capture = () => LoadImageFrame(path, pageIndex)
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be opened as a picture", this, GPALObjectType.Other, ex);
                }
            }

            return retVal;
        }

        /// <summary>
        /// One page of a picture file, as a picture of its own that keeps the file's resolution.
        /// </summary>
        private static Bitmap LoadImageFrame(string path, int pageIndex)
        {
            Bitmap retVal;

            using (System.Drawing.Image picture = System.Drawing.Image.FromFile(path))
            {
                if (true == picture.FrameDimensionsList.Contains(FrameDimension.Page.Guid))
                    picture.SelectActiveFrame(FrameDimension.Page, pageIndex);

                retVal = CopyBitmap(picture);
            }

            return retVal;
        }

        /// <summary>
        /// A copy of a picture, pixel for pixel, with its resolution. new Bitmap(picture) would not do: it draws a
        /// picture at its resolution, so a 300 DPI page copied that way comes out three times larger and cut off.
        /// </summary>
        private static Bitmap CopyBitmap(System.Drawing.Image picture)
        {
            Bitmap retVal = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppArgb);

            retVal.SetResolution(picture.HorizontalResolution, picture.VerticalResolution);

            // on white, since a transparent background is read as black
            using (Graphics graphics = Graphics.FromImage(retVal))
            {
                graphics.Clear(Color.White);
                graphics.DrawImage(picture, new Rectangle(0, 0, picture.Width, picture.Height));
            }

            return retVal;
        }

        /// <summary>
        /// Captures a browser element as the page shows it: from the page itself when the browser is headless, on
        /// a hidden desktop or set to search images in the page, else from the screen where the element is. Its
        /// rectangle comes from where GPAL's mouse would find it, on every engine: its place in the page less the
        /// scroll, plus the frames it is in. The capture of the page is ImageHelper's last screenshot, kept for
        /// ImageHelper and replaced by its next capture, so it is not disposed here.
        /// </summary>
        private static Bitmap CaptureElement(IGPALElement element)
        {
            Bitmap retVal;
            GPALElement gpalElement = element as GPALElement;
            Browser.Browser browser = gpalElement?.Browser;
            bool fromPage = null != browser
                && (true == browser.BrowserSettings.UseHeadless || true == browser.BrowserSettings.HiddenDesktop || true == browser.BrowserSettings.ImageSearchInPage);

            if (null == browser)
                retVal = CaptureScreen(new Rectangle(element.Location, element.Size));
            else if (true == fromPage)
            {
                new ImageHelper().CaptureScreen(browser).ToBitmap(out Bitmap page);
                retVal = CropBitmap(page, Browser.ElementHelper.ElementRectangle(browser, gpalElement, false));
            }
            else
                retVal = CaptureScreen(Browser.ElementHelper.ElementRectangle(browser, gpalElement, true));

            return retVal;
        }

        /// <summary>
        /// Captures an application element as its window draws it, which works wherever the window is.
        /// </summary>
        private static Bitmap CaptureAutomationElement(IGPALAutomationElement element)
        {
            Bitmap retVal;
            GPALAutomationElement automation = element as GPALAutomationElement;

            // an element found by an image has no automation element of its own, only where the match was on the screen
            if (null == automation?.Ae)
                retVal = CaptureScreen(new Rectangle(automation.Gae.Location, automation.Gae.Size));
            else
            {
                System.Windows.Rect box = automation.Ae.Current.BoundingRectangle;
                IntPtr window = TopWindowOf(automation.Ae);

                GetWindowRect(window, out RECT windowBox);

                using (Bitmap drawn = ImageHelper.CaptureWindow(window, windowBox.Right - windowBox.Left, windowBox.Bottom - windowBox.Top))
                    retVal = CropBitmap(drawn, new Rectangle((int)box.X - windowBox.Left, (int)box.Y - windowBox.Top, (int)box.Width, (int)box.Height));
            }

            return retVal;
        }

        /// <summary>
        /// The top window an automation element is in: the nearest window at or above it, then that window's top.
        /// </summary>
        private static IntPtr TopWindowOf(System.Windows.Automation.AutomationElement element)
        {
            IntPtr retVal = IntPtr.Zero;
            System.Windows.Automation.AutomationElement current = element;

            while (null != current && IntPtr.Zero == retVal)
            {
                retVal = new IntPtr(current.Current.NativeWindowHandle);
                current = System.Windows.Automation.TreeWalker.RawViewWalker.GetParent(current);
            }

            return GetAncestor(retVal, GA_ROOT);
        }

        /// <summary>
        /// Copies a part of the screen.
        /// </summary>
        private static Bitmap CaptureScreen(Rectangle area)
        {
            Bitmap retVal = new Bitmap(Math.Max(1, area.Width), Math.Max(1, area.Height), PixelFormat.Format32bppArgb);

            using (Graphics graphics = Graphics.FromImage(retVal))
                graphics.CopyFromScreen(area.Left, area.Top, 0, 0, retVal.Size);

            return retVal;
        }

        /// <summary>
        /// A part of a picture, as a picture of its own; the part is kept inside the picture.
        /// </summary>
        private static Bitmap CropBitmap(Bitmap picture, Rectangle area)
        {
            Rectangle inside = Rectangle.Intersect(area, new Rectangle(0, 0, picture.Width, picture.Height));
            Bitmap retVal = new Bitmap(Math.Max(1, inside.Width), Math.Max(1, inside.Height), PixelFormat.Format32bppArgb);

            using (Graphics graphics = Graphics.FromImage(retVal))
            {
                graphics.Clear(Color.White);
                graphics.DrawImage(picture, new Rectangle(0, 0, retVal.Width, retVal.Height), inside, GraphicsUnit.Pixel);
            }

            return retVal;
        }

        /// <summary>
        /// The resolution a picture was made at. A capture of the screen is 96 DPI. A picture file says its own,
        /// except that a gif cannot and a png or jpg often says 72 or 96 whatever it is. So a picture shaped like a
        /// letter or A4 page, standing or on its side, with its short side larger than a screen shows a page, is a
        /// scan, and unless it says a resolution of 150 or more its resolution is its short side over the 8.5
        /// inches of a letter page. Any other picture keeps the resolution it says.
        /// </summary>
        private static int SourceDpiOf(Bitmap picture, bool isCapture)
        {
            int retVal = SCREEN_DPI;
            int shortSide = Math.Min(picture.Width, picture.Height);
            float shape = (float)Math.Max(picture.Width, picture.Height) / Math.Max(1, shortSide);
            bool isPage = SCAN_WIDTH <= shortSide && 1.2f <= shape && shape <= 1.5f;
            int says = 0 < picture.HorizontalResolution ? (int)Math.Round(picture.HorizontalResolution) : SCREEN_DPI;

            if (false == isCapture && true == isPage && says < SURE_SCAN_DPI)
                retVal = (int)Math.Round(shortSide / LETTER_WIDTH);
            else if (false == isCapture)
                retVal = says;

            return retVal;
        }

        private static Rectangle ToRectangle(ClientRectangle region)
        {
            return new Rectangle((int)region.Left, (int)region.Top, (int)region.Width, (int)region.Height);
        }

        /// <summary>
        /// Only one input is read, the last one named.
        /// </summary>
        private void ClearInput()
        {
            OCRSettings.InputFile = null;
            OCRSettings.InputImage = null;
            OCRSettings.InputElement = null;
            OCRSettings.InputAutomationElement = null;
            OCRSettings.InputRegion = null;
        }

        /// <summary>
        /// The characters of a standard whitelist. Accented letters are written as escapes so this file stays ASCII.
        /// </summary>
        private static string WhitelistFor(OCRWhitelist whitelist)
        {
            const string digits = "0123456789";
            const string numberMarks = ".,-";
            const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
            const string spanish = "\u00e1\u00e9\u00ed\u00f3\u00fa\u00fc\u00f1\u00c1\u00c9\u00cd\u00d3\u00da\u00dc\u00d1";
            const string french = "\u00e0\u00e2\u00e6\u00e7\u00e9\u00e8\u00ea\u00eb\u00ee\u00ef\u00f4\u0153\u00f9\u00fb\u00fc\u00ff\u00c0\u00c2\u00c6\u00c7\u00c9\u00c8\u00ca\u00cb\u00ce\u00cf\u00d4\u0152\u00d9\u00db\u00dc\u0178";
            const string german = "\u00e4\u00f6\u00fc\u00df\u00c4\u00d6\u00dc";
            string retVal;

            switch (whitelist)
            {
                case OCRWhitelist.Numeric:
                    retVal = digits;
                    break;
                case OCRWhitelist.Letters:
                case OCRWhitelist.EnglishLetters:
                    retVal = letters;
                    break;
                case OCRWhitelist.Alphanumeric:
                case OCRWhitelist.EnglishAlphanumeric:
                    retVal = letters + digits;
                    break;
                case OCRWhitelist.Punctuation:
                    retVal = ".,!?;:'\"-()[]{}";
                    break;
                case OCRWhitelist.SpanishLetters:
                    retVal = letters + spanish;
                    break;
                case OCRWhitelist.SpanishAlphanumeric:
                    retVal = letters + spanish + digits;
                    break;
                case OCRWhitelist.FrenchLetters:
                    retVal = letters + french;
                    break;
                case OCRWhitelist.FrenchAlphanumeric:
                    retVal = letters + french + digits;
                    break;
                case OCRWhitelist.GermanLetters:
                    retVal = letters + german;
                    break;
                case OCRWhitelist.GermanAlphanumeric:
                    retVal = letters + german + digits;
                    break;
                default:
                    // EnglishNumeric, SpanishNumeric, FrenchNumeric, GermanNumeric
                    retVal = digits + numberMarks;
                    break;
            }

            return retVal;
        }

        private const uint GA_ROOT = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out RECT box);
    }
}
