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
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    // RenderTo is the presentation half of the converter. SaveTo re-encodes the data so it can be read back in;
    // RenderTo lays it out for people in one document that is not read back: an HTML report, a PDF of it, a
    // markdown document or a text table. SaveTo splits a multi-file input into a file each; RenderTo gathers them
    // into one document, a section each.
    public partial class GPALConverter
    {
        // a PDF of a long table takes the printing browser longer, so the wait grows with the rows, up to five minutes
        private const int RENDER_WAIT_MS = 30000;
        private const int RENDER_WAIT_PER_ROW_MS = 20;
        private const int RENDER_WAIT_MAX_MS = 300000;

        // One block of the rendered document: its title, its column names, its rows, and whether its rows are shown
        // as cards, a box per row with each value under its name, which suits objects better than a wide table
        private class RenderSection
        {
            public string Title { get; set; }
            public List<string> Header { get; set; } = new List<string>();
            public List<List<string>> Rows { get; set; } = new List<List<string>>();
            public bool AsCards { get; set; }
        }

        /// <summary>
        /// Lays the input out for people in one file; SaveTo writes data to be read back, RenderTo writes a document
        /// to be read. The file's extension picks what is made:<br/>
        /// .html or .htm: a report, a table for rows of data and a card for each object.<br/>
        /// .pdf: the same report, printed by a headless Chrome or Edge, which opens no window; it needs one of them
        /// installed.<br/>
        /// .md: a markdown document, with a table for rows and a list for each object.<br/>
        /// .txt: a plain text table, and each object's values under their names.<br/>
        /// A file input naming several files is gathered into one document, a section for each file; a file that
        /// cannot be read is left out with an event naming it, and the rest is rendered. The column names are
        /// WithColumnName's, place by place, then the ones the input carries. The file takes its next name, the way
        /// GPALFile.Next names files, when there is something to write, so an existing file is not written over
        /// unless the GPALFile says to.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Converter
        ///     .WithInput((GPALFile)@"C:\reports\*.csv")
        ///     .RenderTo((GPALFile)@"C:\reports\week.pdf");
        /// </code>
        /// </example>
        /// <param name="outputFile">The file to write; its extension picks the format</param>
        /// <returns>Fluent interface to continue the conversion</returns>
        public IAllowConverterInputAndActions RenderTo(GPALFile outputFile)
        {
            string extension = RenderExtension(outputFile?.Filename);

            if (true == string.IsNullOrEmpty(outputFile?.Filename))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said what to render to. Pass RenderTo the file to write", this, GPALObjectType.Converter);
            else if (0 <= outputFile.Filename.IndexOfAny(Path.GetInvalidPathChars()))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{outputFile.Filename}] holds a character Windows does not take in a file name, so nothing was written", this, GPALObjectType.Converter);
            else if (".html" != extension && ".htm" != extension && ".pdf" != extension && ".md" != extension && ".txt" != extension)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"RenderTo writes .html, .pdf, .md or .txt, so nothing was written to [{outputFile.Filename}]", this, GPALObjectType.Converter);
            else
            {
                List<RenderSection> sections = RenderSections();

                if (0 == sections.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Nothing in the input could be rendered, so [{outputFile.Filename}] was not written", this, GPALObjectType.Converter);
                else
                    WriteRendered(outputFile, extension, sections);
            }

            return this;
        }

        // The input as sections: one for each file of a file input, each dictionary of a dictionary input, or one for
        // any other input. A part that cannot be read, or has no rows, is left out with an event, and the rest are kept.
        // Column names follow the converter's own rule: WithColumnName's names first, place by place, then the names
        // the input carries
        private List<RenderSection> RenderSections()
        {
            List<RenderSection> retVal = new List<RenderSection>();
            List<string> callerNames = 0 < ConverterSettings.ColumnNames.Count() ? new List<string>(ConverterSettings.ColumnNames[0]) : new List<string>();
            DataFormat inputFormat = ConverterSettings.InDataFormat.FirstOrDefault();

            if (null != ConverterSettings.InputFile)
            {
                List<string> filenames = ConverterSettings.InputFile.Filenames;

                for (int fileIndex = 0; fileIndex < filenames.Count; fileIndex++)
                {
                    string filename = filenames[fileIndex];

                    if (false == File.Exists(filename))
                        GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"There is no file at [{filename}], so it is left out", this, GPALObjectType.Converter);
                    else
                        AddSection(retVal, filename, () => FileSection(filename, fileIndex, callerNames));
                }
            }
            else if (null != ConverterSettings.InputDatabase)
                AddSection(retVal, "the database", () => DatabaseSection());
            else if (DataFormat.DICTIONARY == inputFormat)
            {
                List<Dictionary<object, dynamic>> dictionaries = ConverterSettings.InputDictionary;

                for (int part = 0; part < dictionaries.Count; part++)
                {
                    Dictionary<object, dynamic> records = dictionaries[part];
                    string title = 1 < dictionaries.Count ? $"Part {part + 1}" : null;

                    AddSection(retVal, title ?? "the dictionary", () => RecordsSection(title, records, callerNames));
                }
            }
            else
                AddSection(retVal, "the input", () => InputSection(inputFormat, callerNames));

            return retVal;
        }

        // A section read by read, kept when it has rows; a part with no rows, or one that cannot be read, is left out
        // with an event naming it
        private void AddSection(List<RenderSection> sections, string part, Func<RenderSection> read)
        {
            try
            {
                RenderSection section = read();

                if (0 == section.Rows.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{part}] has no rows, so it is left out", this, GPALObjectType.Converter);
                else
                    sections.Add(section);
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{part}] could not be rendered, so it is left out", this, GPALObjectType.Converter, ex);
            }
        }

        // The converted input as a grid, as SaveTo(ref grid) makes it but without its INFO line, since RenderTo, not
        // SaveTo, is the step the workflow asked for
        private IGPALGrid<string> ReadGrid()
        {
            IGPALGrid<string> retVal = GPAL.Grid.ToGPALObject();

            ConverterSettings.OutputDatabase = null;
            ConverterSettings.OutputFile = null;
            ConverterSettings.OutputClassType = retVal.GetType();
            ConverterSettings.OutputClassElementType = ConverterSettings.OutputClassType.GetElementType();
            if (null == ConverterSettings.OutputClassElementType && 0 < ConverterSettings.OutputClassType.GetGenericArguments().Length)
                if (true == ConverterHelper.IsDictionaryType(ConverterSettings.OutputClassType))
                    ConverterSettings.OutputClassElementType = ConverterSettings.OutputClassType.GetGenericArguments()[1];
                else
                    ConverterSettings.OutputClassElementType = ConverterSettings.OutputClassType.GetGenericArguments()[0];
            ConverterSettings.OutputGrid = retVal;
            ConverterSettings.OutDataFormat = DataFormat.GRID;

            Convert(ref retVal);

            return retVal;
        }

        // A grid, string or records input as one section. Records give their names in the grid's first row when the
        // converter wrote one, and so does a delimited string whose first line is its column names
        private RenderSection InputSection(DataFormat inputFormat, List<string> callerNames)
        {
            bool records = DataFormat.JSON == inputFormat || DataFormat.YAML == inputFormat || DataFormat.XML == inputFormat
                || DataFormat.HTML == inputFormat || DataFormat.CLASS == inputFormat;
            IGPALGrid<string> read = ReadGrid();
            bool namesRow = true == records ? ConverterSettings.GridHasNamesRow : (DataFormat.GRID != inputFormat && true == ConverterSettings.InputFirstLineIsColumnHeaders);

            return SectionOf(null, read, namesRow, callerNames, DataFormat.CLASS == inputFormat);
        }

        // A database input as one section, read as Convert reads it: its rows, under its own column names with
        // WithColumnName's laid over them place by place
        private RenderSection DatabaseSection()
        {
            List<string> dbColumns = new List<string>();
            IGPALGrid<string> read = GPAL.Grid.ToGPALObject();

            DatabaseHelper.TokenizeDatabase(null, ConverterSettings.InputDatabase);

            dbColumns.AddRange(((GPALDatabase)ConverterSettings.InputDatabase).DatabaseSettings.ResultColumns);

            if (null != ConverterSettings.InputDatabase.Tokens)
                read.Add(ConverterSettings.InputDatabase.Tokens);

            return SectionOf(null, read, false, ResolveEffectiveColumns(dbColumns), false);
        }

        // One dictionary of a dictionary input as a section, converted as the converter converts records, its names
        // in the first row when they name its fields
        private RenderSection RecordsSection(string title, Dictionary<object, dynamic> records, List<string> callerNames)
        {
            RenderSection retVal;
            bool savedFirstLine = ConverterSettings.FirstLineIsColumnHeaders;
            bool savedNamesRow = ConverterSettings.GridHasNamesRow;
            List<Dictionary<object, dynamic>> savedDictionary = ConverterSettings.InputDictionary;

            try
            {
                ConverterSettings.InputDictionary = new List<Dictionary<object, dynamic>> { records };
                ConverterSettings.FirstLineIsColumnHeaders = true;
                ConverterHelper.ConvertInputDictionaryToDelimitedAndGrid(ConverterSettings, out IGPALGrid<string> read, DataFormat.DICTIONARY);

                retVal = SectionOf(title, read, ConverterSettings.GridHasNamesRow, callerNames, true);
            }
            finally
            {
                ConverterSettings.FirstLineIsColumnHeaders = savedFirstLine;
                ConverterSettings.GridHasNamesRow = savedNamesRow;
                ConverterSettings.InputDictionary = savedDictionary;
            }

            return retVal;
        }

        // One file of a file input as a section, read as SaveTo reads it: with the delimiter, quoting, header line and
        // column names given for it, and the converter's own header line setting when the file was given none. Its
        // first row is its names when its records named their fields or its first line is its column names; otherwise
        // its names are the ones given for it. WithColumnName's names come first, place by place, either way
        private RenderSection FileSection(string filename, int fileIndex, List<string> callerNames)
        {
            GPALFileSettings fileSettings = ((IGPALFileInternal)ConverterSettings.InputFile).FileSettings;
            DataFormat fileFormat = ConverterHelper.GetDataFormatFromExtension(filename);
            bool givenHeaderLine = fileIndex < fileSettings.FirstLineGiven.Count && true == fileSettings.FirstLineGiven[fileIndex];
            bool headerLine = true == givenHeaderLine ? fileSettings.FirstLineIsColumnNames[fileIndex] : ConverterSettings.InputFirstLineIsColumnHeaders;
            bool records = DataFormat.JSON == fileFormat || DataFormat.YAML == fileFormat || DataFormat.XML == fileFormat || DataFormat.HTML == fileFormat;
            GPALConverter reader = new GPALConverter();
            GPALFile readerFile = ConverterSettings.InputFile.WithSettingsOf(filename, fileIndex);
            List<string> fileNames = fileSettings.ColumnNamesFromCode(fileIndex);

            // names one list gives every file reach this file too, as the whole file reads it, with this file's header
            // line setting given with them so the names do not change it
            if (null != fileNames && null == ((IGPALFileInternal)readerFile).FileSettings.ColumnNamesFromCode(0))
                readerFile.WithColumnNames(fileNames.ToArray()).WithFirstLineIsColumnNames(headerLine);

            reader.WithInput(readerFile);

            if (false == givenHeaderLine && true == ConverterSettings.InputFirstLineIsColumnHeaders)
                reader.WithFirstLineHasColumnNames(true);

            IGPALGrid<string> read = reader.ReadGrid();

            // the grid starts with a names row when records name their fields, when a header line names the columns,
            // or when names were set in code for a file with no header line, as the converter names its grid. That
            // row already holds the file's names, made unique, so only the converter's names are laid over it
            bool namesRow = true == records ? reader.ConverterSettings.GridHasNamesRow : (true == headerLine || null != fileNames);

            return SectionOf(Path.GetFileName(filename), read, namesRow, true == namesRow ? callerNames : Overlay(callerNames, fileNames), false);
        }

        // A converted grid as a section. When the grid starts with a names row, that row is the names and the rest are
        // the rows; otherwise every row is data. Names given are laid over the names, place by place
        private static RenderSection SectionOf(string title, IGPALGrid<string> read, bool namesRow, List<string> givenNames, bool asCards)
        {
            List<List<string>> rows = read.Select(row => row.Select(cell => cell ?? string.Empty).ToList()).ToList();
            RenderSection retVal = new RenderSection { Title = title, AsCards = asCards };

            if (true == namesRow && 0 < rows.Count)
            {
                retVal.Header = Overlay(givenNames, rows[0]);
                retVal.Rows = rows.Skip(1).ToList();
            }
            else
            {
                retVal.Header = new List<string>(givenNames ?? new List<string>());
                retVal.Rows = rows;
            }

            return retVal;
        }

        // Names given laid over the names the input carries, as the converter's ResolveEffectiveColumns lays
        // WithColumnName over a source's columns: every place a name was given takes it, and the input's names fill
        // the places after
        private static List<string> Overlay(List<string> givenNames, List<string> inputNames)
        {
            List<string> given = givenNames ?? new List<string>();
            List<string> input = inputNames ?? new List<string>();

            return Enumerable.Range(0, Math.Max(given.Count, input.Count))
                .Select(column => column < given.Count ? given[column] : input[column])
                .ToList();
        }

        // The sections written in the format the extension names, to the file's next name. The document is built first,
        // so nothing is written unless it is ready. A file this call made is removed when its write breaks partway; a
        // file that was there before is never removed
        private void WriteRendered(GPALFile outputFile, string extension, List<RenderSection> sections)
        {
            string name = null;
            bool existed = false;
            DateTime? savingAt = null;
            int rows = sections.Sum(section => section.Rows.Count);
            string title = Path.GetFileNameWithoutExtension(outputFile.Filename);

            try
            {
                string document = ".md" == extension ? RenderMarkdown(title, sections)
                    : ".txt" == extension ? RenderText(title, sections)
                    : RenderHtml(title, sections);

                name = outputFile.Next.Filename;
                existed = File.Exists(name);
                FileHelper.EnsureFolderFor(name);

                savingAt = DateTime.UtcNow;

                if (".pdf" == extension)
                    RenderPdf(name, document, rows, existed, savingAt.Value);
                else
                {
                    File.WriteAllText(name, document);
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{rows}] rows from [{sections.Count}] inputs into [{name}]", this, GPALObjectType.Converter);
                }
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name ?? outputFile.Filename}] could not be written", this, GPALObjectType.Converter, ex);

                if (null != savingAt && false == existed)
                    RemoveRendered(name);
            }
        }

        // The HTML printed to a PDF by a headless Chrome or Edge. The HTML is written beside the PDF under a name of its
        // own, so no file of the user's is touched, for the printing browser to open, and removed after on every path.
        // The PDF counts as printed only when the file was written after the print began; a file this call made and a
        // failed print left behind is removed, and one that was there before is not
        private void RenderPdf(string name, string html, int rows, bool existed, DateTime startedUtc)
        {
            string htmlPath = $"{name}.{Guid.NewGuid():N}.html";
            int waitMs = Math.Min(RENDER_WAIT_MAX_MS, RENDER_WAIT_MS + rows * RENDER_WAIT_PER_ROW_MS);

            try
            {
                File.WriteAllText(htmlPath, html);

                bool exitedCleanly = Browser.HeadlessPrinter.PrintHtmlToPdf(htmlPath, name, null, waitMs, "RenderTo", GPALEventType.ERROR, this, GPALObjectType.Converter);
                bool printed = true == File.Exists(name) && File.GetLastWriteTimeUtc(name) >= startedUtc.AddSeconds(-2);

                if (true == exitedCleanly && true == printed)
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{rows}] rows into [{name}]", this, GPALObjectType.Converter);
                else if (true == exitedCleanly)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"The printing browser finished but wrote no [{name}]", this, GPALObjectType.Converter);
                else if (false == existed)
                    RemoveRendered(name);
            }
            finally
            {
                RemoveRendered(htmlPath);
            }
        }

        // A file RenderTo wrote for its own use, or began and could not finish, removed
        private void RemoveRendered(string path)
        {
            try
            {
                if (true == File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be removed", this, GPALObjectType.Converter, ex);
            }
        }

        // The report as HTML: a heading, then each section as a table, or a card for each row
        private static string RenderHtml(string title, List<RenderSection> sections)
        {
            StringBuilder html = new StringBuilder();

            html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>").Append(WebUtility.HtmlEncode(title)).Append("</title><style>")
                .Append("body{font-family:'Segoe UI',Arial,sans-serif;font-size:10pt;color:#222;margin:24px}")
                .Append("h1{font-size:16pt;margin:0 0 12px}h2{font-size:12pt;margin:24px 0 8px}")
                .Append("table{border-collapse:collapse;width:100%}th,td{border:1px solid #bbb;padding:4px 6px;text-align:left;vertical-align:top}")
                .Append("th{background:#eee}tr{page-break-inside:avoid}")
                .Append(".card{border:1px solid #bbb;border-radius:4px;padding:8px 10px;margin:8px 0;page-break-inside:avoid}")
                .Append(".card div{margin:2px 0}.card b{display:inline-block;min-width:25%}")
                .Append("</style></head><body><h1>").Append(WebUtility.HtmlEncode(title)).Append("</h1>");

            foreach (RenderSection section in sections)
            {
                if (null != section.Title)
                    html.Append("<h2>").Append(WebUtility.HtmlEncode(section.Title)).Append("</h2>");

                if (true == section.AsCards)
                    foreach (List<string> row in section.Rows)
                    {
                        html.Append("<div class=\"card\">");

                        for (int column = 0; column < row.Count; column++)
                            html.Append("<div><b>").Append(WebUtility.HtmlEncode(ColumnName(section, column))).Append("</b> ").Append(WebUtility.HtmlEncode(row[column])).Append("</div>");

                        html.Append("</div>");
                    }
                else
                {
                    html.Append("<table>");

                    // named columns get a header row, with Column 1, Column 2 and on for any row wider than the names
                    if (0 < section.Header.Count)
                    {
                        int columns = Math.Max(section.Header.Count, section.Rows.Select(row => row.Count).DefaultIfEmpty(0).Max());

                        html.Append("<thead><tr>");

                        for (int column = 0; column < columns; column++)
                            html.Append("<th>").Append(WebUtility.HtmlEncode(ColumnName(section, column))).Append("</th>");

                        html.Append("</tr></thead>");
                    }

                    html.Append("<tbody>");

                    foreach (List<string> row in section.Rows)
                    {
                        html.Append("<tr>");

                        foreach (string cell in row)
                            html.Append("<td>").Append(WebUtility.HtmlEncode(cell)).Append("</td>");

                        html.Append("</tr>");
                    }

                    html.Append("</tbody></table>");
                }
            }

            html.Append("</body></html>");

            return html.ToString();
        }

        // The report as markdown: a heading, then each section as a table, or a list for each row
        private static string RenderMarkdown(string title, List<RenderSection> sections)
        {
            StringBuilder markdown = new StringBuilder();

            markdown.Append("# ").Append(MarkdownCell(title)).Append("\n\n");

            foreach (RenderSection section in sections)
            {
                if (null != section.Title)
                    markdown.Append("## ").Append(MarkdownCell(section.Title)).Append("\n\n");

                int columns = Math.Max(section.Header.Count, section.Rows.Select(row => row.Count).DefaultIfEmpty(0).Max());

                if (true == section.AsCards)
                    foreach (List<string> row in section.Rows)
                    {
                        for (int column = 0; column < row.Count; column++)
                            markdown.Append("- **").Append(MarkdownCell(ColumnName(section, column))).Append("**: ").Append(MarkdownCell(row[column])).Append('\n');

                        markdown.Append('\n');
                    }
                else
                {
                    // markdown needs a header row, so a grid without names gets Column 1, Column 2 and on
                    markdown.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, columns).Select(column => MarkdownCell(ColumnName(section, column))))).Append(" |\n");
                    markdown.Append("| ").Append(string.Join(" | ", Enumerable.Repeat("---", columns))).Append(" |\n");

                    foreach (List<string> row in section.Rows)
                        markdown.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, columns).Select(column => MarkdownCell(column < row.Count ? row[column] : string.Empty)))).Append(" |\n");

                    markdown.Append('\n');
                }
            }

            return markdown.ToString();
        }

        // The report as plain text: a title, then each section as a table ruled with + - and |, or each row's
        // values under their names
        private static string RenderText(string title, List<RenderSection> sections)
        {
            StringBuilder text = new StringBuilder();

            text.Append(title).Append(Environment.NewLine).Append(new string('=', title.Length)).Append(Environment.NewLine).Append(Environment.NewLine);

            foreach (RenderSection section in sections)
            {
                if (null != section.Title)
                    text.Append(section.Title).Append(Environment.NewLine).Append(new string('-', section.Title.Length)).Append(Environment.NewLine);

                if (true == section.AsCards)
                    foreach (List<string> row in section.Rows)
                    {
                        int nameWidth = Enumerable.Range(0, row.Count).Select(column => OneLine(ColumnName(section, column)).Length).DefaultIfEmpty(0).Max();

                        for (int column = 0; column < row.Count; column++)
                            text.Append(OneLine(ColumnName(section, column)).PadRight(nameWidth)).Append("  ").Append(OneLine(row[column])).Append(Environment.NewLine);

                        text.Append(Environment.NewLine);
                    }
                else
                    text.Append(TextTable(section)).Append(Environment.NewLine);
            }

            return text.ToString();
        }

        // One section as a text table, each column as wide as its widest value
        private static string TextTable(RenderSection section)
        {
            StringBuilder table = new StringBuilder();
            int columns = Math.Max(section.Header.Count, section.Rows.Select(row => row.Count).DefaultIfEmpty(0).Max());
            List<List<string>> lines = new List<List<string>>();

            if (0 < section.Header.Count)
                lines.Add(Enumerable.Range(0, columns).Select(column => OneLine(ColumnName(section, column))).ToList());

            lines.AddRange(section.Rows.Select(row => Enumerable.Range(0, columns).Select(column => OneLine(column < row.Count ? row[column] : string.Empty)).ToList()));

            List<int> widths = Enumerable.Range(0, columns).Select(column => lines.Select(line => line[column].Length).DefaultIfEmpty(0).Max()).ToList();
            string rule = "+" + string.Join("+", widths.Select(width => new string('-', width + 2))) + "+";

            table.Append(rule).Append(Environment.NewLine);

            for (int line = 0; line < lines.Count; line++)
            {
                table.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, columns).Select(column => lines[line][column].PadRight(widths[column])))).Append(" |").Append(Environment.NewLine);

                // a rule under the column names, and one to close the table
                if ((0 == line && 0 < section.Header.Count) || lines.Count - 1 == line)
                    table.Append(rule).Append(Environment.NewLine);
            }

            return table.ToString();
        }

        // A column's name, or Column 1, Column 2 and on when the section has none for it
        private static string ColumnName(RenderSection section, int column)
        {
            return column < section.Header.Count && false == string.IsNullOrEmpty(section.Header[column])
                ? section.Header[column]
                : $"Column {column + 1}";
        }

        // A value on one line, its line breaks and tabs as spaces, for a table cell
        private static string OneLine(string value)
        {
            return (value ?? string.Empty).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        }

        // A value as a markdown table cell or list item, on one line and shown as written: backslashes first, then the
        // characters markdown or HTML would read as markup, each escaped
        private static string MarkdownCell(string value)
        {
            StringBuilder retVal = new StringBuilder();

            foreach (char character in OneLine(value))
            {
                if ('&' == character)
                    retVal.Append("&amp;");
                else if ('<' == character)
                    retVal.Append("&lt;");
                else if ('>' == character)
                    retVal.Append("&gt;");
                else if (0 <= "\\`*_[]#|~".IndexOf(character))
                    retVal.Append('\\').Append(character);
                else
                    retVal.Append(character);
            }

            return retVal.ToString();
        }

        // A file name's extension, lower case with its dot, read from the name itself, since Path.GetExtension throws
        // on .NET Framework for a name holding a character such as | or "
        private static string RenderExtension(string path)
        {
            string retVal = string.Empty;
            string name = path ?? string.Empty;
            int dot = name.LastIndexOf('.');
            int folder = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));

            if (dot > folder)
                retVal = name.Substring(dot).ToLowerInvariant();

            return retVal;
        }
    }
}
