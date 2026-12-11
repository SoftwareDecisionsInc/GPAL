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
using System.IO;
using System.Linq;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// Opens PDF files for GPAL.PDF. The GPAL.PDF package provides one and registers it with
    /// <see cref="GPAL.RegisterPDFReader"/>; GPAL itself has none, so it carries no PDF library.
    /// </summary>
    public interface IPDFReader
    {
        /// <summary>Opens the PDF at <paramref name="path"/>.</summary>
        /// <param name="path">The PDF file</param>
        /// <returns>The open document, which the caller disposes</returns>
        IPDFDocument Open(string path);
    }

    /// <summary>
    /// An open PDF. Pages are counted from 0 here; GPAL.PDF's WithPage counts from 1.
    /// </summary>
    public interface IPDFDocument : IDisposable
    {
        /// <summary>How many pages the document has.</summary>
        int PageCount { get; }

        /// <summary>The characters in a page's text layer, each with its box in points from the page's top left.</summary>
        /// <param name="pageIndex">The page, counted from 0</param>
        /// <returns>The characters in the order the PDF holds them; none for a scanned page</returns>
        List<PageCharacter> ReadPageCharacters(int pageIndex);

        /// <summary>A page's text layer as plain text, line by line.</summary>
        /// <param name="pageIndex">The page, counted from 0</param>
        /// <returns>The text; empty for a scanned page</returns>
        string ReadPageText(int pageIndex);

        /// <summary>Draws a page as a picture on a white background.</summary>
        /// <param name="pageIndex">The page, counted from 0</param>
        /// <param name="dpi">The resolution to draw it at</param>
        /// <returns>The picture, which the caller disposes</returns>
        Bitmap RenderPage(int pageIndex, int dpi);
    }

    /// <summary>
    /// One character on a page and the box it sits in, measured from the page's top left.
    /// </summary>
    public class PageCharacter
    {
        /// <summary>The character.</summary>
        public char Char { get; set; }

        /// <summary>Its box. Left and Top are its top left corner; Y grows down the page.</summary>
        public RectangleF Box { get; set; }
    }

    internal class PDFSettings
    {
        public GPALFile InputFile { get; set; }

        // 0 is every page
        public int Page { get; set; } = 0;

        public int DPI { get; set; } = GPALPDFReader.DEFAULT_DPI;
    }

    /// <summary>
    /// A PDF file: its text, its tables and its pages as pictures. The reading is done by the GPAL.PDF package,
    /// registered once at startup with GPALPDF.Register().<br/>
    /// Instantiated with GPAL.PDF
    /// </summary>
    /// <example>
    /// <code>
    /// IGPALGrid&lt;string&gt; rows = null;
    /// GPAL.PDF
    ///     .WithInput((GPALFile)@"C:\downloads\statement.pdf")
    ///     .SaveTo(ref rows);
    ///
    /// Bitmap page = null;
    /// GPAL.PDF
    ///     .WithInput((GPALFile)@"C:\downloads\scan.pdf")
    ///     .WithPage(2)
    ///     .WithDPI(300)
    ///     .SaveTo(ref page);
    /// </code>
    /// </example>
    public class GPALPDFReader : IGPALPDF, IAllowPDFInput, IAllowPDFSettings
    {
        /// <summary>The resolution a page is drawn at when WithDPI is not called; 300 is the usual one for reading print.</summary>
        internal const int DEFAULT_DPI = 300;

        // a letter page at 600 DPI is about 34 million pixels, 134 MB in memory; past that one page can exhaust a
        // 32-bit process
        private const int MIN_DPI = 72;
        private const int MAX_DPI = 600;

        internal PDFSettings PDFSettings { get; set; }

        internal GPALPDFReader()
        {
            PDFSettings = new PDFSettings();
        }

        public IGPALPDF ToGPALObject()
        {
            return this;
        }

        /// <summary>
        /// The PDF to read.
        /// </summary>
        /// <param name="file">The PDF file</param>
        /// <returns>Fluent interface to pick the page and save what is read</returns>
        public IAllowPDFSettings WithInput(GPALFile file)
        {
            PDFSettings.InputFile = file;
            return this;
        }

        /// <summary>
        /// The page to read, counted from 1. Not called, or 0, is every page.
        /// </summary>
        /// <param name="page">The page number</param>
        /// <returns>Fluent interface to save what is read</returns>
        public IAllowPDFSettings WithPage(int page)
        {
            PDFSettings.Page = page;
            return this;
        }

        /// <summary>
        /// The resolution a page is drawn at by SaveTo(ref Bitmap) and SaveTo(GPALFile), from 72 to 600. 300 when not
        /// called, the usual resolution for reading print; a value outside the range is set to the nearest end of it.
        /// </summary>
        /// <param name="dpi">Dots per inch</param>
        /// <returns>Fluent interface to save what is read</returns>
        public IAllowPDFSettings WithDPI(int dpi)
        {
            PDFSettings.DPI = Math.Max(MIN_DPI, Math.Min(MAX_DPI, dpi));

            if (PDFSettings.DPI != dpi)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A DPI of [{dpi}] is outside 72 to 600, so [{PDFSettings.DPI}] is used", this, GPALObjectType.Other);

            return this;
        }

        /// <summary>
        /// The text layer as a table: words on the same line make a row, and the gaps that run down the whole page
        /// split the rows into cells, so an empty cell stays empty in its own column. A line whose first cell is
        /// empty and that sits right under the line above, closer than half a line, is the rest of that row, the
        /// way a long name wraps in a table cell, and its text is added to the cells above it.<br/>
        /// A grid passed in keeps what it has and gets these rows added to it; null gets a new grid. A scanned page
        /// has no text layer and gives no rows; draw it with SaveTo(ref Bitmap) and read it with GPAL.OCR.
        /// </summary>
        /// <param name="grid">Receives the rows</param>
        /// <returns>The PDF</returns>
        public IGPALPDF SaveTo(ref IGPALGrid<string> grid)
        {
            IGPALGrid<string> read = GPAL.Grid.ToGPALObject();
            List<int> scanned = new List<int>();

            bool opened = ForEachPage("read its table", (document, pageIndex) =>
            {
                List<PageCharacter> characters = document.ReadPageCharacters(pageIndex);

                if (true == characters.All(character => char.IsWhiteSpace(character.Char) || char.IsControl(character.Char)))
                    scanned.Add(pageIndex + 1);
                else
                    foreach (List<string> row in TextLayout.ToRows(TextLayout.ToWords(characters)))
                        read.AddRow(row);
            });

            ReportScanned(scanned);

            if (true == opened)
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Read [{read.Count()}] rows from [{PDFSettings.InputFile.Filename}]", this, GPALObjectType.Other);

            if (null == grid)
                grid = read;
            else
                grid.Add(read);

            return this;
        }

        /// <summary>
        /// The text layer as plain text, line by line, the pages one after another. A string passed in keeps what
        /// it has and gets this text added after it. A scanned page has no text layer and gives no text; draw it
        /// with SaveTo(ref Bitmap) and read it with GPAL.OCR.
        /// </summary>
        /// <param name="text">Receives the text</param>
        /// <returns>The PDF</returns>
        public IGPALPDF SaveTo(ref string text)
        {
            List<string> pages = new List<string>();
            List<int> scanned = new List<int>();

            bool opened = ForEachPage("read its text", (document, pageIndex) =>
            {
                string pageText = document.ReadPageText(pageIndex);

                if (true == string.IsNullOrWhiteSpace(pageText))
                    scanned.Add(pageIndex + 1);
                else
                    pages.Add(pageText.Trim());
            });

            ReportScanned(scanned);

            string read = string.Join(Environment.NewLine, pages);

            if (true == opened)
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Read [{read.Length}] characters from [{PDFSettings.InputFile.Filename}]", this, GPALObjectType.Other);

            if (true == string.IsNullOrEmpty(text))
                text = read;
            else if (0 < read.Length)
                text = text + Environment.NewLine + read;

            return this;
        }

        /// <summary>
        /// One page drawn as a picture at the WithDPI resolution, on a white background, ready for GPAL.OCR. A
        /// Bitmap holds one page: the WithPage page, or page 1 of a longer PDF when WithPage is not called, with a
        /// warning that says so. The Bitmap passed in is replaced, not drawn on.
        /// </summary>
        /// <param name="page">Receives the picture</param>
        /// <returns>The PDF</returns>
        public IGPALPDF SaveTo(ref Bitmap page)
        {
            Bitmap drawn = null;

            using (IPDFDocument document = OpenInput())
            {
                if (null != document)
                {
                    int pageNumber = PDFSettings.Page;

                    if (0 == pageNumber)
                    {
                        pageNumber = 1;

                        if (1 < document.PageCount)
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A Bitmap holds one page and [{PDFSettings.InputFile.Filename}] has [{document.PageCount}], so page 1 was drawn. Name the page with WithPage, or save every page with SaveTo(GPALFile)", this, GPALObjectType.Other);
                    }

                    if (true == IsPage(document, pageNumber))
                    {
                        try
                        {
                            drawn = document.RenderPage(pageNumber - 1, PDFSettings.DPI);
                            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Drew page [{pageNumber}] of [{PDFSettings.InputFile.Filename}] at [{PDFSettings.DPI}] DPI", this, GPALObjectType.Other);
                        }
                        catch (Exception ex)
                        {
                            GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Page [{pageNumber}] of [{PDFSettings.InputFile.Filename}] could not be drawn", this, GPALObjectType.Other, ex);
                        }
                    }
                }
            }

            page = drawn;
            return this;
        }

        /// <summary>
        /// The pages drawn as pictures at the WithDPI resolution, one file per page: the WithPage page, or every
        /// page when WithPage is not called. The file's extension picks the format: png, jpg, tif, bmp or gif, and
        /// png for any other. Each page takes the file's next name, the way GPALFile.Next names files, so the
        /// pages of a long PDF are numbered from the name given and an existing file is not written over unless
        /// the GPALFile says to.
        /// </summary>
        /// <param name="file">The picture file to write</param>
        /// <returns>The PDF</returns>
        public IGPALPDF SaveTo(GPALFile file)
        {
            int written = 0;

            if (true == string.IsNullOrEmpty(file?.Filename))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said where to write the pages. Pass SaveTo the picture file to write", this, GPALObjectType.Other);
            else
            {
                bool opened = ForEachPage("draw it", (document, pageIndex) =>
                {
                    string name = file.Next.Filename;

                    FileHelper.EnsureFolderFor(name);

                    using (Bitmap drawn = document.RenderPage(pageIndex, PDFSettings.DPI))
                        drawn.Save(name, FormatFor(name));

                    written++;
                });

                if (true == opened)
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Wrote [{written}] page pictures from [{PDFSettings.InputFile.Filename}] at [{PDFSettings.DPI}] DPI", this, GPALObjectType.Other);
            }

            return this;
        }

        /// <summary>
        /// Opens the WithInput file and runs <paramref name="perPage"/> on the WithPage page, or on every page.
        /// </summary>
        /// <param name="doing">What is done to a page, for the message when one fails</param>
        /// <param name="perPage">Runs once a page, with the open document and the page counted from 0</param>
        /// <returns>True when the PDF opened</returns>
        private bool ForEachPage(string doing, Action<IPDFDocument, int> perPage)
        {
            bool retVal = false;

            using (IPDFDocument document = OpenInput())
            {
                if (null != document)
                {
                    retVal = true;
                    IEnumerable<int> pageNumbers = 0 == PDFSettings.Page
                        ? Enumerable.Range(1, document.PageCount)
                        : new[] { PDFSettings.Page };

                    foreach (int pageNumber in pageNumbers)
                        if (true == IsPage(document, pageNumber))
                        {
                            try
                            {
                                perPage(document, pageNumber - 1);
                            }
                            catch (Exception ex)
                            {
                                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Page [{pageNumber}] of [{PDFSettings.InputFile.Filename}] could not {doing}", this, GPALObjectType.Other, ex);
                            }
                        }
                }
            }

            return retVal;
        }

        /// <summary>
        /// Opens the WithInput file with the registered PDF reader.
        /// </summary>
        /// <returns>The open document, or null when there is no reader, no file or no PDF in it, with an error saying which</returns>
        private IPDFDocument OpenInput()
        {
            IPDFDocument retVal = null;
            string path = PDFSettings.InputFile?.Filename;

            if (null == GPAL.PDFReader)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Reading a PDF needs the GPAL.PDF package, added and registered with GPALPDF.Register() at startup, so [{path}] was not read", this, GPALObjectType.Other);
            else if (true == string.IsNullOrEmpty(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said which PDF to read. Use .WithInput first", this, GPALObjectType.Other);
            else if (false == File.Exists(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"There is no file at [{path}]", this, GPALObjectType.Other);
            else
            {
                try
                {
                    retVal = GPAL.PDFReader.Open(path);
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be opened as a PDF", this, GPALObjectType.Other, ex);
                }
            }

            return retVal;
        }

        /// <summary>
        /// Whether the document has page <paramref name="pageNumber"/>, with an error when it does not.
        /// </summary>
        /// <param name="document">The open document</param>
        /// <param name="pageNumber">The page, counted from 1</param>
        /// <returns>True when the page is there</returns>
        private bool IsPage(IPDFDocument document, int pageNumber)
        {
            bool retVal = 1 <= pageNumber && pageNumber <= document.PageCount;

            if (false == retVal)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{PDFSettings.InputFile.Filename}] has [{document.PageCount}] pages, so there is no page [{pageNumber}]", this, GPALObjectType.Other);

            return retVal;
        }

        /// <summary>
        /// Says which pages had no text layer, since those are scans that need GPAL.OCR.
        /// </summary>
        /// <param name="scanned">The pages with no text, counted from 1</param>
        private void ReportScanned(List<int> scanned)
        {
            if (0 < scanned.Count)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Pages [{string.Join(", ", scanned)}] of [{PDFSettings.InputFile.Filename}] have no text layer, so they are scans. Draw them with SaveTo(ref Bitmap) or SaveTo(GPALFile) and read them with GPAL.OCR", this, GPALObjectType.Other);
        }

        /// <summary>
        /// The picture format a file's extension names.
        /// </summary>
        /// <param name="name">The file name</param>
        /// <returns>The format; png for an extension that names none</returns>
        private static System.Drawing.Imaging.ImageFormat FormatFor(string name)
        {
            System.Drawing.Imaging.ImageFormat retVal;

            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".jpg":
                case ".jpeg":
                    retVal = System.Drawing.Imaging.ImageFormat.Jpeg;
                    break;
                case ".tif":
                case ".tiff":
                    retVal = System.Drawing.Imaging.ImageFormat.Tiff;
                    break;
                case ".bmp":
                    retVal = System.Drawing.Imaging.ImageFormat.Bmp;
                    break;
                case ".gif":
                    retVal = System.Drawing.Imaging.ImageFormat.Gif;
                    break;
                default:
                    retVal = System.Drawing.Imaging.ImageFormat.Png;
                    break;
            }

            return retVal;
        }
    }
}
