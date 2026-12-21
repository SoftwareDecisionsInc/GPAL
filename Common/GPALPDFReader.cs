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
    /// Writes PDF files for GPAL.PDF's RenderTo. The GPAL.PDF package provides one and registers it with
    /// <see cref="GPAL.RegisterPDFWriter"/>; GPAL itself has none, so it carries no PDF library.
    /// </summary>
    public interface IPDFWriter
    {
        /// <summary>Joins PDFs into one, in the order given.</summary>
        /// <param name="pdfs">The PDFs, each as the bytes of its file</param>
        /// <returns>The joined PDF's bytes</returns>
        byte[] Merge(IReadOnlyList<byte[]> pdfs);

        /// <summary>Takes a run of pages out of a PDF as a PDF of their own.</summary>
        /// <param name="pdf">The PDF's bytes</param>
        /// <param name="fromIndex">The first page, counted from 0</param>
        /// <param name="toIndex">The last page, counted from 0</param>
        /// <returns>The pages' PDF bytes</returns>
        byte[] Pages(byte[] pdf, int fromIndex, int toIndex);

        /// <summary>Makes a PDF with one picture on each page, each page the size of its picture.</summary>
        /// <param name="pictures">The pictures, in page order</param>
        /// <returns>The PDF's bytes</returns>
        byte[] FromPictures(IReadOnlyList<PDFPicture> pictures);
    }

    /// <summary>
    /// A picture for one page of a PDF: the picture as a JPEG, and the page's size in points, 72 to the inch.
    /// </summary>
    public class PDFPicture
    {
        /// <summary>The picture, encoded as a JPEG.</summary>
        public byte[] Jpeg { get; set; }

        /// <summary>The page's width in points.</summary>
        public int Width { get; set; }

        /// <summary>The page's height in points.</summary>
        public int Height { get; set; }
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
        // every WithInput since the last action, in the order given
        public List<GPALFile> InputFiles { get; } = new List<GPALFile>();

        // when a SaveTo or RenderTo last ran; null until one does. The next WithInput starts a new set of inputs,
        // so an object read once and given another file reads that file alone
        public DateTime? ActedAt { get; set; }

        // 0 is every page
        public int Page { get; set; } = 0;

        public int DPI { get; set; } = GPALPDFReader.DEFAULT_DPI;
    }

    /// <summary>
    /// PDF files: their text, their tables and their pages as pictures, and every one of them joined into one
    /// file. The reading and writing are done by the GPAL.PDF package, registered once at startup with
    /// GPALPDF.Register(). SaveTo splits: a file per page. RenderTo gathers: one file from every input.<br/>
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
    ///
    /// GPAL.PDF
    ///     .WithInput((GPALFile)@"C:\cases\post1.pdf")
    ///     .WithInput((GPALFile)@"C:\cases\post2.pdf")
    ///     .WithInput((GPALFile)@"C:\cases\receipt.jpg")
    ///     .RenderTo((GPALFile)@"C:\cases\case.pdf");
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

        private const double POINTS_PER_INCH = 72.0;

        // RenderTo's stacked picture: JPEG cannot be taller or wider than 65,535 pixels. The pages and the stacked
        // picture are in memory together, about twice the picture's size, so a 32-bit process gets a smaller limit
        private const long MAX_PICTURE_SIDE = 65000;
        private static long MaxPicturePixels => true == Environment.Is64BitProcess ? 100000000L : 40000000L;

        private static readonly System.Drawing.Imaging.ImageCodecInfo JpegCodec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()
            .First(codec => codec.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);

        private static readonly System.Drawing.Imaging.ImageCodecInfo TiffCodec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()
            .First(codec => codec.FormatID == System.Drawing.Imaging.ImageFormat.Tiff.Guid);

        // EXIF orientation, the way a camera says how the picture was held
        private const int EXIF_ORIENTATION = 0x0112;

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
        /// A PDF to read. Called again, each file is added after the last, and the SaveTo or RenderTo that follows
        /// works on them in that order. A WithInput after a SaveTo or RenderTo starts a new set of inputs. RenderTo
        /// also takes pictures (jpg, png, tif, bmp, gif), each frame a page, into a .pdf, .tif or stacked picture.
        /// </summary>
        /// <param name="file">The PDF file, or for RenderTo, a picture file</param>
        /// <returns>Fluent interface to pick the page and save what is read</returns>
        public IAllowPDFSettings WithInput(GPALFile file)
        {
            if (null != PDFSettings.ActedAt)
            {
                PDFSettings.InputFiles.Clear();
                PDFSettings.ActedAt = null;
            }

            PDFSettings.InputFiles.Add(file);
            return this;
        }

        /// <summary>
        /// The page to read in each input, counted from 1. Not called, or 0, is every page.
        /// </summary>
        /// <param name="page">The page number</param>
        /// <returns>Fluent interface to save what is read</returns>
        public IAllowPDFSettings WithPage(int page)
        {
            PDFSettings.Page = page;
            return this;
        }

        /// <summary>
        /// The resolution a PDF page is drawn at by SaveTo(ref Bitmap), SaveTo(GPALFile) and RenderTo to a .tif or a
        /// picture, from 72 to 600. 300 when not called, the usual resolution for reading print; a value outside the
        /// range is set to the nearest end of it.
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
            Dictionary<string, List<int>> scanned = new Dictionary<string, List<int>>();
            List<string> opened = new List<string>();

            ForEachPage("read its table", (document, pageIndex, path) =>
            {
                List<PageCharacter> characters = document.ReadPageCharacters(pageIndex);

                if (true == characters.All(character => char.IsWhiteSpace(character.Char) || char.IsControl(character.Char)))
                    AddScanned(scanned, path, pageIndex);
                else
                {
                    foreach (List<string> row in TextLayout.ToRows(TextLayout.ToWords(characters)))
                        read.AddRow(row);

                    AddOnce(opened, path);
                }
            });

            ReportScanned(scanned);

            if (0 < opened.Count)
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Read [{read.Count()}] rows from [{string.Join(", ", opened)}]", this, GPALObjectType.Other);

            if (null == grid)
                grid = read;
            else
                grid.Add(read);

            PDFSettings.ActedAt = DateTime.Now;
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
            List<string> opened = new List<string>();
            string read = ReadText(opened, null);

            if (0 < opened.Count)
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Read [{read.Length}] characters from [{string.Join(", ", opened)}]", this, GPALObjectType.Other);

            if (true == string.IsNullOrEmpty(text))
                text = read;
            else if (0 < read.Length)
                text = text + Environment.NewLine + read;

            PDFSettings.ActedAt = DateTime.Now;
            return this;
        }

        /// <summary>
        /// One page drawn as a picture at the WithDPI resolution, on a white background, ready for GPAL.OCR. A
        /// Bitmap holds one page: the WithPage page of the first input, or its page 1 when WithPage is not called,
        /// with a warning that says so. The Bitmap passed in is replaced, not drawn on.
        /// </summary>
        /// <param name="page">Receives the picture</param>
        /// <returns>The PDF</returns>
        public IGPALPDF SaveTo(ref Bitmap page)
        {
            Bitmap drawn = null;
            string path = PDFSettings.InputFiles.FirstOrDefault()?.Filename;

            if (1 < PDFSettings.InputFiles.Count)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A Bitmap holds one page, so it is drawn from the first of the [{PDFSettings.InputFiles.Count}] inputs, [{path}]. Save every page with SaveTo(GPALFile), or all of them in one picture with RenderTo", this, GPALObjectType.Other);

            if (true == IsPicture(path))
                PublishPictureInput(path);
            else
            {
                // the document's own count and close are caught too, so a damaged file is named, not thrown
                try
                {
                    using (IPDFDocument document = OpenInput(path))
                    {
                        if (null != document)
                        {
                            int pageNumber = PDFSettings.Page;

                            if (0 == pageNumber)
                            {
                                pageNumber = 1;

                                if (1 < document.PageCount)
                                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"A Bitmap holds one page and [{path}] has [{document.PageCount}], so page 1 was drawn. Name the page with WithPage, or save every page with SaveTo(GPALFile)", this, GPALObjectType.Other);
                            }

                            if (true == IsPage(document, pageNumber, path))
                            {
                                drawn = document.RenderPage(pageNumber - 1, PDFSettings.DPI);
                                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Drew page [{pageNumber}] of [{path}] at [{PDFSettings.DPI}] DPI", this, GPALObjectType.Other);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"A page of [{path}] could not be drawn", this, GPALObjectType.Other, ex);
                }
            }

            page = drawn;
            PDFSettings.ActedAt = DateTime.Now;
            return this;
        }

        /// <summary>
        /// The pages drawn as pictures at the WithDPI resolution, one file per page: the WithPage page of each
        /// input, or every page when WithPage is not called. The file's extension picks the format: png, jpg, tif,
        /// bmp or gif, and png for any other. Each page takes the file's next name, the way GPALFile.Next names
        /// files, so the pages are numbered from the name given, on through every input, and an existing file is
        /// not written over unless the GPALFile says to.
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
                List<string> opened = new List<string>();

                ForEachPage("draw it", (document, pageIndex, path) =>
                {
                    string name = file.Next.Filename;

                    FileHelper.EnsureFolderFor(name);

                    using (Bitmap drawn = document.RenderPage(pageIndex, PDFSettings.DPI))
                        drawn.Save(name, FormatFor(name));

                    written++;
                    AddOnce(opened, path);
                });

                if (0 < opened.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Wrote [{written}] page pictures from [{string.Join(", ", opened)}] at [{PDFSettings.DPI}] DPI", this, GPALObjectType.Other);
            }

            PDFSettings.ActedAt = DateTime.Now;
            return this;
        }

        /// <summary>
        /// Every input gathered into one file; SaveTo splits, RenderTo gathers. The file's extension picks what is
        /// made:<br/>
        /// .pdf: the inputs joined into one PDF in the order given, the WithPage page of each or every page.<br/>
        /// .tif: every page drawn, one page to a frame.<br/>
        /// .png, .jpg, .bmp, .gif: every page drawn and stacked top to bottom in one picture, with a gray band
        /// between pages. Pages past 65,000 pixels high or wide, or past 100 million pixels (40 million in a 32-bit
        /// program), are left out with a warning; render to .tif, or lower WithDPI, to have all of them.<br/>
        /// .txt: the text of every page, as SaveTo(ref string) reads it.<br/>
        /// A PDF's pages are drawn at the WithDPI resolution. A picture input (jpg, png, tif, bmp or gif) is a page as
        /// it is, turned the way the camera says it was held, every frame of a tif a page of its own, and WithPage
        /// takes that frame; in a .pdf each picture page is the size of the picture. A picture has no text, so a .txt
        /// leaves it out.<br/>
        /// What can go in goes in: an input or page that cannot be read is left out with an event naming it, and the
        /// rest is written. The file takes its next name, the way GPALFile.Next names files, when there is something
        /// to write, so an existing file is not written over unless the GPALFile says to.
        /// </summary>
        /// <param name="file">The file to write</param>
        /// <returns>The PDF</returns>
        public IGPALPDF RenderTo(GPALFile file)
        {
            string extension = ExtensionOf(file?.Filename);

            if (true == string.IsNullOrEmpty(file?.Filename))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said what to render to. Pass RenderTo the file to write", this, GPALObjectType.Other);
            else if (0 <= file.Filename.IndexOfAny(Path.GetInvalidPathChars()))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{file.Filename}] holds a character Windows does not take in a file name, so nothing was written", this, GPALObjectType.Other);
            else if (0 == PDFSettings.InputFiles.Count)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Nothing said what to render to [{file.Filename}]. Use .WithInput first", this, GPALObjectType.Other);
            else if (".pdf" == extension)
                RenderPdf(file);
            else if (".tif" == extension || ".tiff" == extension)
                RenderTiff(file);
            else if (true == IsPicture(file.Filename))
                RenderPicture(file);
            else if (".txt" == extension)
                RenderText(file);
            else
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"RenderTo writes .pdf, .tif, .png, .jpg, .bmp, .gif or .txt, so nothing was written to [{file.Filename}]", this, GPALObjectType.Other);

            PDFSettings.ActedAt = DateTime.Now;
            return this;
        }

        // Joins the inputs into one PDF: each PDF, or its WithPage page, and each run of pictures made into pages.
        // An input that cannot go in is left out with an event, and the rest is joined
        private void RenderPdf(GPALFile file)
        {
            List<byte[]> parts = new List<byte[]>();
            List<string[]> partNames = new List<string[]>();
            List<PDFPicture> pictures = new List<PDFPicture>();
            List<string> pictureOwners = new List<string>();

            if (null == GPAL.PDFWriter)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Writing a PDF needs the GPAL.PDF package, added and registered with GPALPDF.Register() at startup, so [{file.Filename}] was not written", this, GPALObjectType.Other);
            else
            {
                foreach (GPALFile input in PDFSettings.InputFiles)
                {
                    string path = input?.Filename;

                    if (true == IsPicture(path))
                        AddPictures(path, pictures, pictureOwners);
                    else
                    {
                        // a run of pictures before this PDF becomes its pages first, so the order given is kept
                        FlushPictures(pictures, pictureOwners, parts, partNames);
                        AddPdf(path, parts, partNames);
                    }
                }

                FlushPictures(pictures, pictureOwners, parts, partNames);

                if (0 == parts.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"None of [{InputNames()}] could go into [{file.Filename}], so it was not written", this, GPALObjectType.Other);
                else
                    WritePdf(file, parts, partNames);
            }
        }

        // The parts joined and written to the file's next name. When the writer cannot join them all at once, each is
        // tried on its own and joined one at a time, and a part that will not join is left out with an event. The
        // file is removed if the write breaks partway
        private void WritePdf(GPALFile file, List<byte[]> parts, List<string[]> partNames)
        {
            List<string> included = new List<string>();
            byte[] joined = null;
            string name = null;
            DateTime? savingAt = null;

            if (1 == parts.Count)
            {
                joined = parts[0];
                included.AddRange(partNames[0]);
            }
            else
            {
                try
                {
                    joined = GPAL.PDFWriter.Merge(parts);
                    included.AddRange(partNames.SelectMany(names => names).Distinct());
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, "The inputs could not be joined at once, so they are joined one at a time", this, GPALObjectType.Other, ex);
                    joined = JoinEach(parts, partNames, included);
                }
            }

            if (null == joined)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"None of the inputs could be joined, so [{file.Filename}] was not written", this, GPALObjectType.Other);
            else
            {
                try
                {
                    name = file.Next.Filename;
                    FileHelper.EnsureFolderFor(name);

                    savingAt = DateTime.Now;
                    File.WriteAllBytes(name, joined);

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{included.Count}] of [{PDFSettings.InputFiles.Count}] inputs into [{name}]: [{string.Join(", ", included)}]", this, GPALObjectType.Other);
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name ?? file.Filename}] could not be written", this, GPALObjectType.Other, ex);

                    if (null != savingAt)
                        RemovePartial(name);
                }
            }
        }

        // Each part tried on its own first, by joining it to itself, so a part the writer cannot take is left out
        // with an event wherever it stands, even first. The parts that pass are joined one at a time, and what went
        // in is added to included. Null when no part can be joined
        private byte[] JoinEach(List<byte[]> parts, List<string[]> partNames, List<string> included)
        {
            byte[] retVal = null;

            for (int part = 0; part < parts.Count; part++)
            {
                try
                {
                    GPAL.PDFWriter.Merge(new List<byte[]> { parts[part], parts[part] });

                    retVal = null == retVal ? parts[part] : GPAL.PDFWriter.Merge(new List<byte[]> { retVal, parts[part] });
                    included.AddRange(partNames[part].Where(partName => false == included.Contains(partName)));
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{string.Join(", ", partNames[part])}] could not be joined, so it is left out", this, GPALObjectType.Other, ex);
                }
            }

            return retVal;
        }

        // One PDF input, or its WithPage page, added to the parts to join. It is opened first, so a file that is not
        // a PDF, is damaged or needs a password is named, and a page past the end is named before the writer is
        // asked for it
        private void AddPdf(string path, List<byte[]> parts, List<string[]> partNames)
        {
            try
            {
                using (IPDFDocument document = OpenInput(path))
                {
                    if (null != document && 0 == PDFSettings.Page)
                    {
                        parts.Add(File.ReadAllBytes(path));
                        partNames.Add(new[] { path });
                    }
                    else if (null != document && true == IsPage(document, PDFSettings.Page, path))
                    {
                        parts.Add(GPAL.PDFWriter.Pages(File.ReadAllBytes(path), PDFSettings.Page - 1, PDFSettings.Page - 1));
                        partNames.Add(new[] { path });
                    }
                }
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be read as a PDF", this, GPALObjectType.Other, ex);
            }
        }

        // A picture input's frames, or its WithPage frame, added as PDF pages, each with the file it came from
        private void AddPictures(string path, List<PDFPicture> pictures, List<string> pictureOwners)
        {
            ForEachFrame(path, frame =>
            {
                using (frame)
                    pictures.Add(PageOf(frame));

                pictureOwners.Add(path);
            });
        }

        // The pictures gathered so far made into PDF pages and added to the parts to join. When the writer cannot take
        // them all at once, each is made into its own part, and one it cannot take is left out with an event
        private void FlushPictures(List<PDFPicture> pictures, List<string> pictureOwners, List<byte[]> parts, List<string[]> partNames)
        {
            if (0 < pictures.Count)
            {
                try
                {
                    parts.Add(GPAL.PDFWriter.FromPictures(pictures.ToList()));
                    partNames.Add(pictureOwners.Distinct().ToArray());
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{string.Join(", ", pictureOwners.Distinct())}] could not be made into PDF pages at once, so they are made one at a time", this, GPALObjectType.Other, ex);

                    for (int picture = 0; picture < pictures.Count; picture++)
                    {
                        try
                        {
                            parts.Add(GPAL.PDFWriter.FromPictures(new List<PDFPicture> { pictures[picture] }));
                            partNames.Add(new[] { pictureOwners[picture] });
                        }
                        catch (Exception pictureEx)
                        {
                            GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"A page of [{pictureOwners[picture]}] could not be made into a PDF page, so it is left out", this, GPALObjectType.Other, pictureEx);
                        }
                    }
                }

                pictures.Clear();
                pictureOwners.Clear();
            }
        }

        /// <summary>
        /// Each frame of a picture input, or its WithPage frame, drawn onto white and turned the way the camera says
        /// it was held, handed to <paramref name="perFrame"/>, which disposes it. A tif's frames are its pages; a
        /// gif's frames are steps of an animation, so a gif is one page. A frame that cannot be drawn is left out with
        /// an event, and the rest go on.
        /// </summary>
        /// <param name="path">The picture file</param>
        /// <param name="perFrame">Runs once a frame</param>
        /// <param name="stopped">True when the frames still to come are no longer wanted; null to draw them all</param>
        private void ForEachFrame(string path, Action<Bitmap> perFrame, Func<bool> stopped = null)
        {
            if (false == File.Exists(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"There is no file at [{path}]", this, GPALObjectType.Other);
            else
            {
                try
                {
                    using (Image picture = Image.FromFile(path))
                    {
                        bool paged = picture.FrameDimensionsList.Contains(System.Drawing.Imaging.FrameDimension.Page.Guid);
                        int frames = true == paged ? picture.GetFrameCount(System.Drawing.Imaging.FrameDimension.Page) : 1;
                        RotateFlipType turn = TurnFor(picture);

                        if (0 != PDFSettings.Page && (0 > PDFSettings.Page || PDFSettings.Page > frames))
                            GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{path}] has [{frames}] pages, so there is no page [{PDFSettings.Page}]", this, GPALObjectType.Other);
                        else
                        {
                            IEnumerable<int> wanted = 0 == PDFSettings.Page ? Enumerable.Range(0, frames) : new[] { PDFSettings.Page - 1 };

                            foreach (int frame in wanted)
                                if (false == (stopped?.Invoke() ?? false))
                                {
                                    try
                                    {
                                        if (true == paged)
                                            picture.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Page, frame);

                                        perFrame(FrameOf(picture, turn));
                                    }
                                    catch (Exception ex)
                                    {
                                        GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Page [{frame + 1}] of [{path}] could not be drawn", this, GPALObjectType.Other, ex);
                                    }
                                }
                        }
                    }
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be read as a picture", this, GPALObjectType.Other, ex);
                }
            }
        }

        // The picture's current frame drawn onto white, since a transparent picture shows black in some viewers and
        // on a PDF page, turned upright, at its own resolution, the two resolutions swapped for a quarter turn. The
        // Bitmap is let go when it cannot be finished, so a failure does not hold its memory
        private static Bitmap FrameOf(Image picture, RotateFlipType turn)
        {
            float dpiX = 0 < picture.HorizontalResolution ? picture.HorizontalResolution : 96;
            float dpiY = 0 < picture.VerticalResolution ? picture.VerticalResolution : 96;
            bool sideways = RotateFlipType.Rotate90FlipNone == turn || RotateFlipType.Rotate90FlipX == turn
                || RotateFlipType.Rotate270FlipNone == turn || RotateFlipType.Rotate270FlipX == turn;
            Bitmap retVal = new Bitmap(picture.Width, picture.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);

            try
            {
                using (Graphics graphics = Graphics.FromImage(retVal))
                {
                    graphics.Clear(Color.White);
                    graphics.DrawImage(picture, new Rectangle(0, 0, picture.Width, picture.Height));
                }

                retVal.RotateFlip(turn);
                retVal.SetResolution(true == sideways ? dpiY : dpiX, true == sideways ? dpiX : dpiY);
            }
            catch
            {
                retVal.Dispose();
                throw;
            }

            return retVal;
        }

        // A drawn frame as one PDF page: the frame as a JPEG, the page sized in points from its resolution, at least
        // one point each way
        private static PDFPicture PageOf(Bitmap frame)
        {
            PDFPicture retVal;

            using (MemoryStream jpeg = new MemoryStream())
            using (System.Drawing.Imaging.EncoderParameters quality = JpegQuality())
            {
                frame.Save(jpeg, JpegCodec, quality);

                retVal = new PDFPicture
                {
                    Jpeg = jpeg.ToArray(),
                    Width = Math.Max(1, (int)Math.Round(frame.Width * POINTS_PER_INCH / frame.HorizontalResolution)),
                    Height = Math.Max(1, (int)Math.Round(frame.Height * POINTS_PER_INCH / frame.VerticalResolution))
                };
            }

            return retVal;
        }

        // The turn that stands a picture up the way the camera's EXIF orientation says it was held; none when it
        // says nothing
        private static RotateFlipType TurnFor(Image picture)
        {
            RotateFlipType retVal = RotateFlipType.RotateNoneFlipNone;

            if (true == picture.PropertyIdList.Contains(EXIF_ORIENTATION))
            {
                byte[] value = picture.GetPropertyItem(EXIF_ORIENTATION).Value;
                int orientation = null != value && 1 < value.Length ? BitConverter.ToUInt16(value, 0) : 1;

                switch (orientation)
                {
                    case 2: retVal = RotateFlipType.RotateNoneFlipX; break;
                    case 3: retVal = RotateFlipType.Rotate180FlipNone; break;
                    case 4: retVal = RotateFlipType.Rotate180FlipX; break;
                    case 5: retVal = RotateFlipType.Rotate90FlipX; break;
                    case 6: retVal = RotateFlipType.Rotate90FlipNone; break;
                    case 7: retVal = RotateFlipType.Rotate270FlipX; break;
                    case 8: retVal = RotateFlipType.Rotate270FlipNone; break;
                }
            }

            return retVal;
        }

        /// <summary>
        /// Every page of every input drawn, in the order given, and handed to <paramref name="perPage"/> with the file
        /// it came from; perPage disposes it. A PDF's pages are drawn at the WithDPI resolution and a picture's frames
        /// as they are. A page that cannot be drawn is left out with an event naming it.
        /// </summary>
        /// <param name="perPage">Runs once a page</param>
        /// <param name="stopped">True when the pages still to come are no longer wanted; null to draw them all</param>
        private void ForEachDrawnPage(Action<Bitmap, string> perPage, Func<bool> stopped = null)
        {
            ForEachPage("draw it",
                (document, pageIndex, path) => perPage(document.RenderPage(pageIndex, PDFSettings.DPI), path),
                path => ForEachFrame(path, frame => perPage(frame, path), stopped),
                stopped);
        }

        // Every page drawn into one multi-page tif, one page to a frame, a page at a time so a long PDF is never all
        // in memory at once. A page that cannot be drawn is left out. Once the file cannot be written, no more pages
        // are drawn, and a file whose write broke partway is removed
        private void RenderTiff(GPALFile file)
        {
            Bitmap first = null;
            string name = null;
            int written = 0;
            List<string> included = new List<string>();
            DateTime? writeFailedAt = null;

            // set once the file is being written, so only a file this call began is removed after a failure
            DateTime? savingAt = null;

            ForEachDrawnPage((drawn, path) =>
            {
                try
                {
                    if (null == first)
                    {
                        first = drawn;
                        name = file.Next.Filename;
                        FileHelper.EnsureFolderFor(name);

                        savingAt = DateTime.Now;

                        using (System.Drawing.Imaging.EncoderParameters step = TiffFrame(System.Drawing.Imaging.EncoderValue.MultiFrame))
                            first.Save(name, TiffCodec, step);
                    }
                    else
                        using (drawn)
                        using (System.Drawing.Imaging.EncoderParameters step = TiffFrame(System.Drawing.Imaging.EncoderValue.FrameDimensionPage))
                            first.SaveAdd(drawn, step);

                    written++;

                    if (false == included.Contains(path))
                        included.Add(path);
                }
                catch (Exception ex)
                {
                    writeFailedAt = DateTime.Now;
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name ?? file.Filename}] could not be written", this, GPALObjectType.Other, ex);
                }
            }, () => null != writeFailedAt);

            try
            {
                if (null != first && null == writeFailedAt)
                    using (System.Drawing.Imaging.EncoderParameters step = TiffFrame(System.Drawing.Imaging.EncoderValue.Flush))
                        first.SaveAdd(step);
            }
            catch (Exception ex)
            {
                writeFailedAt = DateTime.Now;
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name}] could not be finished", this, GPALObjectType.Other, ex);
            }
            finally
            {
                // the file stays open until the first page is let go
                first?.Dispose();
            }

            if (null != writeFailedAt && null != savingAt)
                RemovePartial(name);
            else if (null == writeFailedAt && 0 == written)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"No page of [{InputNames()}] could go into [{file.Filename}], so it was not written", this, GPALObjectType.Other);
            else if (null == writeFailedAt)
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{written}] pages from [{string.Join(", ", included)}] into [{name}]", this, GPALObjectType.Other);
        }

        // Every page drawn and stacked top to bottom in one picture, with a gray band a tenth of an inch high between
        // pages. Pages past what one picture holds are left out with a warning
        private void RenderPicture(GPALFile file)
        {
            List<Bitmap> pages = new List<Bitmap>();
            List<string> included = new List<string>();
            int band = Math.Max(1, PDFSettings.DPI / 10);
            int width = 0;
            long height = 0;
            int leftOut = 0;
            string name = null;

            // set once the file is being written, so only a file this call began is removed after a failure
            DateTime? savingAt = null;

            try
            {
                ForEachDrawnPage((drawn, path) =>
                {
                    long nextHeight = height + (0 < pages.Count ? band : 0) + drawn.Height;
                    int nextWidth = Math.Max(width, drawn.Width);

                    // once one page does not fit, the pages after it are left out too, so the picture keeps the order
                    if (0 < leftOut || MAX_PICTURE_SIDE < nextHeight || MAX_PICTURE_SIDE < nextWidth || MaxPicturePixels < nextHeight * nextWidth)
                    {
                        drawn.Dispose();
                        leftOut++;
                    }
                    else
                    {
                        pages.Add(drawn);
                        height = nextHeight;
                        width = nextWidth;

                        if (false == included.Contains(path))
                            included.Add(path);
                    }
                });

                if (0 < leftOut)
                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{leftOut}] pages are past what one picture can hold at [{PDFSettings.DPI}] DPI, so [{file.Filename}] has the first [{pages.Count}]. Render to a .tif, a page to a frame, or lower WithDPI, to have all of them", this, GPALObjectType.Other);

                if (0 == pages.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"No page of [{InputNames()}] could go into [{file.Filename}], so it was not written", this, GPALObjectType.Other);
                else
                {
                    using (Bitmap stacked = new Bitmap(width, (int)height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    {
                        using (Graphics graphics = Graphics.FromImage(stacked))
                        {
                            int top = 0;

                            graphics.Clear(Color.LightGray);

                            foreach (Bitmap page in pages)
                            {
                                graphics.DrawImage(page, new Rectangle(0, top, page.Width, page.Height));
                                top += page.Height + band;
                            }
                        }

                        stacked.SetResolution(PDFSettings.DPI, PDFSettings.DPI);

                        name = file.Next.Filename;
                        FileHelper.EnsureFolderFor(name);

                        savingAt = DateTime.Now;
                        stacked.Save(name, FormatFor(name));
                    }

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{pages.Count}] pages from [{string.Join(", ", included)}] into [{name}]", this, GPALObjectType.Other);
                }
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name ?? file.Filename}] could not be written", this, GPALObjectType.Other, ex);

                if (null != savingAt)
                    RemovePartial(name);
            }
            finally
            {
                foreach (Bitmap page in pages)
                    page.Dispose();
            }
        }

        // The text of every page in one file. A picture has no text, so it is left out with a warning
        private void RenderText(GPALFile file)
        {
            List<string> read = new List<string>();
            string text = ReadText(read, path => GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{path}] is a picture, which has no text, so it is left out of [{file.Filename}]", this, GPALObjectType.Other));

            if (0 == read.Count)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"No text could be read from [{InputNames()}], so [{file.Filename}] was not written", this, GPALObjectType.Other);
            else
            {
                string name = null;

                // set once the file is being written, so only a file this call began is removed after a failure
                DateTime? savingAt = null;

                try
                {
                    name = file.Next.Filename;
                    FileHelper.EnsureFolderFor(name);

                    savingAt = DateTime.Now;
                    File.WriteAllText(name, text);

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{text.Length}] characters from [{string.Join(", ", read)}] into [{name}]", this, GPALObjectType.Other);
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name ?? file.Filename}] could not be written", this, GPALObjectType.Other, ex);

                    if (null != savingAt)
                        RemovePartial(name);
                }
            }
        }

        /// <summary>
        /// The text layer of the WithPage page of each input, or every page, line by line, the pages one after
        /// another, with a warning naming the pages that have none.
        /// </summary>
        /// <param name="read">Receives each input that gave text</param>
        /// <param name="pictureInput">Runs for a picture input in place of the error a read gives; null for the error</param>
        /// <returns>The text</returns>
        private string ReadText(List<string> read, Action<string> pictureInput)
        {
            List<string> pages = new List<string>();
            Dictionary<string, List<int>> scanned = new Dictionary<string, List<int>>();

            ForEachPage("read its text", (document, pageIndex, path) =>
            {
                string pageText = document.ReadPageText(pageIndex);

                if (true == string.IsNullOrWhiteSpace(pageText))
                    AddScanned(scanned, path, pageIndex);
                else
                {
                    pages.Add(pageText.Trim());
                    AddOnce(read, path);
                }
            }, pictureInput);

            ReportScanned(scanned);

            return string.Join(Environment.NewLine, pages);
        }

        /// <summary>
        /// Opens each WithInput file in turn and runs <paramref name="perPage"/> on its WithPage page, or on every
        /// page. A picture input goes to <paramref name="pictureInput"/>, or when there is none, is skipped with an
        /// error that says a read has no pages in it. A page that fails is left out with an event, and the rest run.
        /// </summary>
        /// <param name="doing">What is done to a page, for the message when one fails</param>
        /// <param name="perPage">Runs once a page, with the open document, the page counted from 0, and the file</param>
        /// <param name="pictureInput">Runs once for each picture input; null for the error</param>
        /// <param name="stopped">True when the pages still to come are no longer wanted; null to run them all</param>
        /// <returns>True when at least one PDF opened</returns>
        private bool ForEachPage(string doing, Action<IPDFDocument, int, string> perPage, Action<string> pictureInput = null, Func<bool> stopped = null)
        {
            bool retVal = false;

            if (0 == PDFSettings.InputFiles.Count)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said which PDF to read. Use .WithInput first", this, GPALObjectType.Other);

            foreach (GPALFile input in PDFSettings.InputFiles.Where(input => false == (stopped?.Invoke() ?? false)))
            {
                string path = input?.Filename;

                if (true == IsPicture(path) && null != pictureInput)
                    pictureInput(path);
                else if (true == IsPicture(path))
                    PublishPictureInput(path);
                else
                {
                    // the document's own count and close are caught too, so a damaged file is named and the next
                    // input still runs
                    try
                    {
                        using (IPDFDocument document = OpenInput(path))
                        {
                            if (null != document)
                            {
                                retVal = true;
                                IEnumerable<int> pageNumbers = 0 == PDFSettings.Page
                                    ? Enumerable.Range(1, document.PageCount)
                                    : new[] { PDFSettings.Page };

                                foreach (int pageNumber in pageNumbers.Where(pageNumber => false == (stopped?.Invoke() ?? false)))
                                    if (true == IsPage(document, pageNumber, path))
                                    {
                                        try
                                        {
                                            perPage(document, pageNumber - 1, path);
                                        }
                                        catch (Exception ex)
                                        {
                                            GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Page [{pageNumber}] of [{path}] could not {doing}", this, GPALObjectType.Other, ex);
                                        }
                                    }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be read", this, GPALObjectType.Other, ex);
                    }
                }
            }

            return retVal;
        }

        /// <summary>
        /// Opens a PDF with the registered PDF reader.
        /// </summary>
        /// <param name="path">The PDF file</param>
        /// <returns>The open document, or null when there is no reader, no file or no PDF in it, with an error saying which</returns>
        private IPDFDocument OpenInput(string path)
        {
            IPDFDocument retVal = null;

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
        /// <param name="path">The file, for the message</param>
        /// <returns>True when the page is there</returns>
        private bool IsPage(IPDFDocument document, int pageNumber, string path)
        {
            bool retVal = 1 <= pageNumber && pageNumber <= document.PageCount;

            if (false == retVal)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{path}] has [{document.PageCount}] pages, so there is no page [{pageNumber}]", this, GPALObjectType.Other);

            return retVal;
        }

        // A file added to a list of the files something came from, once
        private static void AddOnce(List<string> files, string path)
        {
            if (false == files.Contains(path))
                files.Add(path);
        }

        // A page with no text layer, kept under its file for ReportScanned
        private static void AddScanned(Dictionary<string, List<int>> scanned, string path, int pageIndex)
        {
            if (false == scanned.ContainsKey(path))
                scanned[path] = new List<int>();

            scanned[path].Add(pageIndex + 1);
        }

        /// <summary>
        /// Says which pages of each file had no text layer, since those are scans that need GPAL.OCR.
        /// </summary>
        /// <param name="scanned">The pages with no text, counted from 1, by file</param>
        private void ReportScanned(Dictionary<string, List<int>> scanned)
        {
            foreach (KeyValuePair<string, List<int>> file in scanned)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Pages [{string.Join(", ", file.Value.Distinct())}] of [{file.Key}] have no text layer, so they are scans. Draw them with SaveTo(ref Bitmap) or SaveTo(GPALFile) and read them with GPAL.OCR", this, GPALObjectType.Other);
        }

        // every input's name, for the messages
        private string InputNames()
        {
            return string.Join(", ", PDFSettings.InputFiles.Select(input => input?.Filename));
        }

        // whether a file is a picture by its extension, so RenderTo makes its frames pages
        private static bool IsPicture(string path)
        {
            string extension = ExtensionOf(path);

            return ".jpg" == extension || ".jpeg" == extension || ".png" == extension || ".tif" == extension
                || ".tiff" == extension || ".bmp" == extension || ".gif" == extension;
        }

        // a file name's extension, lower case with its dot, empty when it has none. Read from the name itself, since
        // Path.GetExtension throws on .NET Framework for a name holding a character such as | or "
        private static string ExtensionOf(string path)
        {
            string retVal = string.Empty;
            string name = path ?? string.Empty;
            int dot = name.LastIndexOf('.');
            int folder = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));

            if (dot > folder)
                retVal = name.Substring(dot).ToLowerInvariant();

            return retVal;
        }

        // a picture handed to a read, which has no pages to read
        private void PublishPictureInput(string path)
        {
            GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{path}] is a picture, not a PDF, so it has no pages to read here. A picture goes in with RenderTo to a .pdf, .tif or picture file, and its text is read with GPAL.OCR", this, GPALObjectType.Other);
        }

        // a file RenderTo began and could not finish, removed so a half-written file is not left behind
        private void RemovePartial(string name)
        {
            try
            {
                if (true == File.Exists(name))
                    File.Delete(name);
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name}] was left half written and could not be removed", this, GPALObjectType.Other, ex);
            }
        }

        // 90, where a photo or a scan keeps its detail at a fraction of the size of a lossless picture
        private static System.Drawing.Imaging.EncoderParameters JpegQuality()
        {
            System.Drawing.Imaging.EncoderParameters retVal = new System.Drawing.Imaging.EncoderParameters(1);
            retVal.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
            return retVal;
        }

        // the step of a multi-page tif being written: the first frame, each frame after it, or the close. The
        // frames are LZW compressed, which keeps every pixel; the close carries the step alone
        private static System.Drawing.Imaging.EncoderParameters TiffFrame(System.Drawing.Imaging.EncoderValue step)
        {
            bool frame = System.Drawing.Imaging.EncoderValue.Flush != step;
            System.Drawing.Imaging.EncoderParameters retVal = new System.Drawing.Imaging.EncoderParameters(true == frame ? 2 : 1);

            retVal.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)step);

            if (true == frame)
                retVal.Param[1] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Compression, (long)System.Drawing.Imaging.EncoderValue.CompressionLZW);

            return retVal;
        }

        /// <summary>
        /// The picture format a file's extension names.
        /// </summary>
        /// <param name="name">The file name</param>
        /// <returns>The format; png for an extension that names none</returns>
        private static System.Drawing.Imaging.ImageFormat FormatFor(string name)
        {
            System.Drawing.Imaging.ImageFormat retVal;

            switch (ExtensionOf(name))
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
