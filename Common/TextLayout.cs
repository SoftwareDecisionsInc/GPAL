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
using System.Linq;

namespace GenerallyPositive
{
    /// <summary>
    /// A word on a page and the box it sits in, measured from the page's top left.
    /// </summary>
    internal class PageWord
    {
        public string Text { get; set; }
        public RectangleF Box { get; set; }
    }

    /// <summary>
    /// Builds rows and cells out of text that only has positions, such as a PDF's text layer or what OCR reads.
    /// Nothing on such a page says where a table's cells are, so they come from where the words sit: words that
    /// share a line make a row, and the stretches across the page that hardly any line has text in are the
    /// boundaries between columns.<br/>
    /// Gaps are measured against the page's usual letter height rather than each letter's own box, since a box is
    /// only as big as the letter's ink: a 1 is narrow and a dash is barely a point tall.
    /// </summary>
    internal static class TextLayout
    {
        // two letters with no space between them are still two words when the gap between them is over this many
        // letter heights; PDFs and OCR mark spaces themselves, so this only splits words set apart by position
        private const float WORD_GAP = 0.5f;

        // two words on a line are one cell when the gap between them is under this many letter heights; a space
        // is about a third of one, and the gap between two narrow columns of numbers can be little more than one
        private const float CELL_GAP = 0.9f;

        // a line with nothing in the first column is part of the line next to it, above or below, when the space
        // between them is under this many letter heights, the way a long name wraps inside a table cell; OCR's
        // word boxes leave a little more room between wrapped lines than a PDF's letters do
        private const float WRAP_GAP = 0.8f;

        // a stretch across the page is a column where at least this share of the lines with more than one cell
        // have a cell, so a title or a note that runs across a gap on a few lines does not close it
        private const float COLUMN_SHARE = 0.05f;

        // what a ruled cell with a mark in it and no words to read reads as
        internal const string MARK = "X";

        // the characters figures are written with: digits, and the marks of dates, times, amounts and shares
        internal const string FIGURES = "0123456789/-.,:$%";

        // marks that give a figure its meaning: a negative amount's brackets, a number's #, signs, comparisons and
        // currencies other than $; the second read cannot give them back, so a cell with one is not read again
        private const string KEPT_MARKS = "()#+<>=~\x00B1\x20AC\x00A5";

        // a cell is figures when it has at least this many digits, no letters and none of KEPT_MARKS
        private const int MIN_DIGITS = 2;

        // figures are read again with this margin around their words, a share of the words' height
        private const float FIGURES_MARGIN = 0.25f;

        /// <summary>
        /// Joins characters into words. A word ends at a space, at a character on another line, and at a gap
        /// wider than a space.
        /// </summary>
        /// <param name="characters">The characters, in the order the page holds them</param>
        /// <returns>The words</returns>
        internal static List<PageWord> ToWords(List<PageCharacter> characters)
        {
            List<PageWord> retVal = new List<PageWord>();
            float letterHeight = UsualHeight(characters.Where(IsMark).Select(character => character.Box));
            string text = "";
            RectangleF box = RectangleF.Empty;

            foreach (PageCharacter character in characters)
            {
                RectangleF next = character.Box;
                bool isMark = IsMark(character);
                bool startsNew = 0 < text.Length
                    && (false == isMark
                        || false == Touches(box, next)
                        || next.Left - box.Right > WORD_GAP * letterHeight
                        || next.Right < box.Left);

                if (true == startsNew)
                {
                    retVal.Add(new PageWord { Text = text, Box = box });
                    text = "";
                }

                if (true == isMark)
                {
                    box = 0 == text.Length ? next : RectangleF.Union(box, next);
                    text += character.Char;
                }
            }

            if (0 < text.Length)
                retVal.Add(new PageWord { Text = text, Box = box });

            return retVal;
        }

        /// <summary>
        /// Lays words out as rows and cells. Words that share a line make a row, and every row has a cell for every
        /// column, so an empty cell stays an empty string in its own column. A line with nothing in the first
        /// column that sits right against the line above or below it, the nearer one when it touches both, is part
        /// of that line's row, and its text joins that row's cells in the order the lines run down the page.
        /// </summary>
        /// <param name="words">The words on one page</param>
        /// <returns>The rows</returns>
        internal static List<List<string>> ToRows(List<PageWord> words)
        {
            List<List<string>> retVal = new List<List<string>>();
            float letterHeight = UsualHeight(words.Select(word => word.Box));
            List<List<PageWord>> lines = ToLines(words);
            List<RectangleF> lineBoxes = lines.Select(Bounds).ToList();
            List<List<PageWord>> cells = lines.Select(line => ToCells(line, letterHeight)).ToList();
            List<RectangleF> columns = ToColumns(cells.Where(line => 1 < line.Count).ToList());
            List<List<string>> lineRows = cells.Select(line => ToRow(line, columns)).ToList();

            // lines that wrap into a neighbor share a group, and each group is one row
            int[] group = Enumerable.Range(0, lines.Count).ToArray();

            for (int line = 0; line < lines.Count; line++)
                if (0 == lineRows[line][0].Length)
                {
                    float gapAbove = 0 < line ? lineBoxes[line].Top - lineBoxes[line - 1].Bottom : float.MaxValue;
                    float gapBelow = line + 1 < lines.Count ? lineBoxes[line + 1].Top - lineBoxes[line].Bottom : float.MaxValue;
                    float gap = Math.Min(gapAbove, gapBelow);

                    if (gap < WRAP_GAP * letterHeight)
                        UnionLines(group, line, gapAbove <= gapBelow ? line - 1 : line + 1);
                }

            // wrapped lines can pick each other, the lines of a cell centered beside a taller one, and end up a group
            // with no first cell; such a group joins the line next to it, above or below, that is nearer, and again
            // until no such group touches another line
            bool joined = true;

            while (true == joined)
            {
                joined = false;

                for (int line = 0; line < lines.Count; line++)
                    if (FindLineGroup(group, line) == line && false == Enumerable.Range(0, lines.Count).Any(other => FindLineGroup(group, other) == line && 0 < lineRows[other][0].Length))
                    {
                        int first = Enumerable.Range(0, lines.Count).First(other => FindLineGroup(group, other) == line);
                        int last = Enumerable.Range(0, lines.Count).Last(other => FindLineGroup(group, other) == line);
                        float gapAbove = 0 < first ? lineBoxes[first].Top - lineBoxes[first - 1].Bottom : float.MaxValue;
                        float gapBelow = last + 1 < lines.Count ? lineBoxes[last + 1].Top - lineBoxes[last].Bottom : float.MaxValue;

                        if (Math.Min(gapAbove, gapBelow) < WRAP_GAP * letterHeight)
                        {
                            UnionLines(group, line, gapAbove <= gapBelow ? first - 1 : last + 1);
                            joined = true;
                        }
                    }
            }

            Dictionary<int, List<string>> rowOfGroup = new Dictionary<int, List<string>>();

            for (int line = 0; line < lines.Count; line++)
            {
                int root = FindLineGroup(group, line);

                if (false == rowOfGroup.ContainsKey(root))
                {
                    rowOfGroup[root] = Enumerable.Repeat("", lineRows[line].Count).ToList();
                    retVal.Add(rowOfGroup[root]);
                }

                List<string> row = rowOfGroup[root];

                for (int column = 0; column < row.Count; column++)
                    if (0 < lineRows[line][column].Length)
                        row[column] = 0 == row[column].Length ? lineRows[line][column] : row[column] + " " + lineRows[line][column];
            }

            return retVal;
        }

        /// <summary>
        /// Whether a cell's text is figures, such as a date or an amount: at least MIN_DIGITS digits, no letters and
        /// none of KEPT_MARKS. Other marks are allowed, since the page's read takes figures for them, a 1 for a
        /// degree sign, a quote or a star, and those are the cells the second read is for.
        /// </summary>
        private static bool IsFigures(string text)
        {
            return MIN_DIGITS <= text.Count(char.IsDigit) && false == text.Any(char.IsLetter) && false == text.Any(letter => 0 <= KEPT_MARKS.IndexOf(letter));
        }

        /// <summary>
        /// Lays words out as rows and cells using a form's ruled lines. Words between two lines across the page are
        /// one row, however many lines of text they take, and words between two lines down the page are one cell;
        /// with fewer than two lines down, the columns come from where the words sit, as they do without ruled lines.
        /// Words above the first line across or below the last are laid out as rows of their own, before and after
        /// the table. With fewer than two lines across there is no ruled table, and every word is laid out by where
        /// it sits. With lines both ways, the cells with no words but a mark in them are handed to
        /// <paramref name="readCells"/> together, which reads each on its own: small print the page's read missed,
        /// or X for a check mark or an x in a box. A row of nothing but marks is kept. The cells that read as
        /// figures, such as a date or an amount, are handed to <paramref name="readFigures"/> together, since a
        /// figure misread as another still looks right, and a cell it reads differently, spaces aside, takes
        /// that read.
        /// </summary>
        /// <param name="words">The words on one page</param>
        /// <param name="grid">The page's ruled lines, or null</param>
        /// <param name="readCells">Reads the cells, from line to line, that have a mark and no words, giving each one's text</param>
        /// <param name="readFigures">Reads the cells that read as figures, each as the box around its words with a
        /// margin, inside its lines, giving each one's figures, or null to keep the page's read</param>
        /// <returns>The rows, each as wide as the widest</returns>
        internal static List<List<string>> ToRows(List<PageWord> words, RuledGrid grid, Func<List<RectangleF>, List<string>> readCells, Func<List<RectangleF>, List<string>> readFigures)
        {
            List<List<string>> retVal;

            if (null == grid || 2 > grid.Rows.Count)
                retVal = ToRows(words);
            else
            {
                float top = grid.Rows[0];
                float bottom = grid.Rows[grid.Rows.Count - 1];
                List<PageWord> inside = words.Where(word => CenterOf(word.Box).Y >= top && CenterOf(word.Box).Y <= bottom).ToList();
                float letterHeight = UsualHeight(inside.Select(word => word.Box));
                List<RectangleF> columns = 2 <= grid.Columns.Count
                    ? grid.Columns.Zip(grid.Columns.Skip(1), (left, right) => RectangleF.FromLTRB(left, 0, right, 0)).ToList()
                    : ToColumns(ToLines(inside).Select(line => ToCells(line, letterHeight)).Where(line => 1 < line.Count).ToList());
                List<List<string>> table = new List<List<string>>();
                List<(List<string> Row, int Column, RectangleF Cell)> marked = new List<(List<string> Row, int Column, RectangleF Cell)>();
                List<(List<string> Row, int Column, RectangleF Cell)> figures = new List<(List<string> Row, int Column, RectangleF Cell)>();

                for (int band = 0; band + 1 < grid.Rows.Count; band++)
                {
                    // the last row takes a word sitting on the bottom line too, so no word is lost between the bands
                    bool last = band + 2 == grid.Rows.Count;
                    List<PageWord> rowWords = inside.Where(word => CenterOf(word.Box).Y >= grid.Rows[band]
                        && (CenterOf(word.Box).Y < grid.Rows[band + 1] || (true == last && CenterOf(word.Box).Y <= grid.Rows[band + 1]))).ToList();

                    List<string> row = Enumerable.Repeat("", Math.Max(1, columns.Count)).ToList();
                    List<RectangleF> boxes = Enumerable.Repeat(RectangleF.Empty, row.Count).ToList();

                    // a cell's lines in order down the page, and each line's words left to right
                    foreach (List<PageWord> line in ToLines(rowWords))
                        foreach (PageWord word in line)
                        {
                            int column = ColumnOf(CenterOf(word.Box).X, word.Box, columns);
                            row[column] = 0 == row[column].Length ? word.Text : row[column] + " " + word.Text;
                            boxes[column] = true == boxes[column].IsEmpty ? word.Box : RectangleF.Union(boxes[column], word.Box);
                        }

                    // a marked cell holds X until it is read with the others; a cell of figures keeps the page's
                    // read until it is read again
                    if (2 <= grid.Columns.Count)
                        for (int column = 0; column < row.Count; column++)
                        {
                            RectangleF cell = RectangleF.FromLTRB(columns[column].Left, grid.Rows[band], columns[column].Right, grid.Rows[band + 1]);

                            if (0 == row[column].Length && true == RuledLines.IsMarked(grid, cell))
                            {
                                row[column] = MARK;
                                marked.Add((row, column, cell));
                            }
                            else if (true == IsFigures(row[column]))
                            {
                                // the words with a margin, but not the cell's lines, which read as a 1 or a bar
                                RectangleF around = boxes[column];

                                around.Inflate(FIGURES_MARGIN * around.Height, FIGURES_MARGIN * around.Height);
                                figures.Add((row, column, RectangleF.Intersect(around, cell)));
                            }
                        }

                    if (true == row.Any(cell => 0 < cell.Length))
                        table.Add(row);
                }

                if (0 < marked.Count)
                {
                    List<string> read = readCells(marked.Select(mark => mark.Cell).ToList());

                    for (int at = 0; at < marked.Count; at++)
                        marked[at].Row[marked[at].Column] = read[at];
                }

                if (0 < figures.Count)
                {
                    List<string> read = readFigures(figures.Select(figure => figure.Cell).ToList());

                    // a cell takes a second read that differs, but not one that only lacks a 1 at either end of the
                    // page's read: the page saw that 1 too, so it is a figure, not the cell's line
                    for (int at = 0; at < figures.Count; at++)
                    {
                        string page = figures[at].Row[figures[at].Column].Replace(" ", "");
                        string again = read[at]?.Replace(" ", "");

                        if (null != again && again != page && page != "1" + again && page != again + "1")
                            figures[at].Row[figures[at].Column] = read[at];
                    }
                }

                retVal = ToRows(words.Where(word => CenterOf(word.Box).Y < top).ToList())
                    .Concat(table)
                    .Concat(ToRows(words.Where(word => CenterOf(word.Box).Y > bottom).ToList()))
                    .ToList();

                int width = retVal.Select(row => row.Count).DefaultIfEmpty(1).Max();

                foreach (List<string> row in retVal)
                    row.AddRange(Enumerable.Repeat("", width - row.Count));
            }

            return retVal;
        }

        /// <summary>
        /// The middle of a box.
        /// </summary>
        private static PointF CenterOf(RectangleF box)
        {
            return new PointF((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
        }

        /// <summary>
        /// Puts two lines in one group.
        /// </summary>
        private static void UnionLines(int[] group, int first, int second)
        {
            group[FindLineGroup(group, first)] = FindLineGroup(group, second);
        }

        /// <summary>
        /// The line that stands for a line's group.
        /// </summary>
        private static int FindLineGroup(int[] group, int line)
        {
            int retVal = line;

            while (group[retVal] != retVal)
                retVal = group[retVal];

            return retVal;
        }

        /// <summary>
        /// One line's cells placed in their columns. A cell on a line of its own, such as a title or a paragraph,
        /// goes in the column where it starts; a cell on a line of several goes in the column its middle is in.
        /// </summary>
        /// <param name="line">The line's cells, left to right</param>
        /// <param name="columns">The columns, left to right</param>
        /// <returns>A cell for every column</returns>
        private static List<string> ToRow(List<PageWord> line, List<RectangleF> columns)
        {
            List<string> retVal = Enumerable.Repeat("", Math.Max(1, columns.Count)).ToList();

            foreach (PageWord cell in line)
            {
                int column = 1 == line.Count
                    ? ColumnOf(cell.Box.Left, RectangleF.Empty, columns)
                    : ColumnOf((cell.Box.Left + cell.Box.Right) / 2, cell.Box, columns);
                retVal[column] = 0 == retVal[column].Length ? cell.Text : retVal[column] + " " + cell.Text;
            }

            return retVal;
        }

        /// <summary>
        /// Groups words into lines, top to bottom, each line's words left to right.
        /// </summary>
        /// <param name="words">The words</param>
        /// <returns>The lines</returns>
        private static List<List<PageWord>> ToLines(List<PageWord> words)
        {
            List<List<PageWord>> retVal = new List<List<PageWord>>();

            foreach (PageWord word in words.OrderBy(word => word.Box.Top))
            {
                // measured against the line's usual top and bottom, not the box around all its words, so one tall
                // or misread word does not pull the line below into it
                List<PageWord> line = retVal.FirstOrDefault(existing => SameLine(LineBand(existing), word.Box));

                if (null == line)
                    retVal.Add(new List<PageWord> { word });
                else
                    line.Add(word);
            }

            return retVal
                .Select(line => line.OrderBy(word => word.Box.Left).ToList())
                .OrderBy(line => Bounds(line).Top)
                .ToList();
        }

        /// <summary>
        /// Joins a line's words into cells: words closer than a column gap are one cell.
        /// </summary>
        /// <param name="line">One line's words, left to right</param>
        /// <param name="letterHeight">The page's usual letter height</param>
        /// <returns>The cells, left to right</returns>
        private static List<PageWord> ToCells(List<PageWord> line, float letterHeight)
        {
            List<PageWord> retVal = new List<PageWord>();

            foreach (PageWord word in line)
            {
                PageWord last = retVal.LastOrDefault();

                if (null != last && word.Box.Left - last.Box.Right < CELL_GAP * letterHeight)
                {
                    last.Text += " " + word.Text;
                    last.Box = RectangleF.Union(last.Box, word.Box);
                }
                else
                    retVal.Add(new PageWord { Text = word.Text, Box = word.Box });
            }

            return retVal;
        }

        /// <summary>
        /// The columns: the stretches across the page where enough lines have a cell, left to right. Each line
        /// counts once wherever one of its cells is, so the stretches between them, where hardly any line has
        /// text, are the gaps between columns.
        /// </summary>
        /// <param name="lines">The lines with more than one cell</param>
        /// <returns>The columns, left to right</returns>
        private static List<RectangleF> ToColumns(List<List<PageWord>> lines)
        {
            List<RectangleF> retVal = new List<RectangleF>();

            if (0 < lines.Count)
            {
                float left = lines.SelectMany(line => line).Min(cell => cell.Box.Left);
                float right = lines.SelectMany(line => line).Max(cell => cell.Box.Right);
                int width = (int)Math.Ceiling(right - left) + 1;
                int[] covered = new int[width];
                int needed = Math.Max(1, (int)Math.Ceiling(COLUMN_SHARE * lines.Count));
                int start = -1;

                foreach (List<PageWord> line in lines)
                {
                    bool[] hasCell = new bool[width];

                    foreach (PageWord cell in line)
                        for (int x = (int)Math.Floor(cell.Box.Left - left); x < (int)Math.Ceiling(cell.Box.Right - left) && x < width; x++)
                            hasCell[x] = true;

                    for (int x = 0; x < width; x++)
                        if (true == hasCell[x])
                            covered[x]++;
                }

                for (int x = 0; x <= width; x++)
                {
                    bool inColumn = x < width && covered[x] >= needed;

                    if (true == inColumn && 0 > start)
                        start = x;
                    else if (false == inColumn && 0 <= start)
                    {
                        retVal.Add(RectangleF.FromLTRB(left + start, 0, left + x, 0));
                        start = -1;
                    }
                }
            }

            return retVal;
        }

        /// <summary>
        /// The column a cell belongs in: the one <paramref name="at"/> falls in, else the one the cell overlaps
        /// most, else the nearest to <paramref name="at"/>.
        /// </summary>
        /// <param name="at">Where across the page the cell is placed by</param>
        /// <param name="cell">The cell's box; an empty box skips the overlap, so only <paramref name="at"/> counts</param>
        /// <param name="columns">The columns, left to right</param>
        /// <returns>The column's index; 0 when there are no columns</returns>
        private static int ColumnOf(float at, RectangleF cell, List<RectangleF> columns)
        {
            int retVal = 0;
            float best = float.MaxValue;

            for (int column = 0; column < columns.Count; column++)
            {
                float overlap = Math.Min(cell.Right, columns[column].Right) - Math.Max(cell.Left, columns[column].Left);
                float distance = at >= columns[column].Left && at <= columns[column].Right
                    ? float.MinValue
                    : 0 < overlap ? -overlap : Math.Min(Math.Abs(at - columns[column].Left), Math.Abs(at - columns[column].Right));

                if (distance < best)
                {
                    best = distance;
                    retVal = column;
                }
            }

            return retVal;
        }

        /// <summary>
        /// Whether a character is ink on the page rather than a space or a line break.
        /// </summary>
        private static bool IsMark(PageCharacter character)
        {
            return false == char.IsWhiteSpace(character.Char) && false == char.IsControl(character.Char);
        }

        /// <summary>
        /// The usual height of a set of boxes, the middle one when they are sorted, so a few dashes and commas
        /// do not pull it down.
        /// </summary>
        /// <returns>The height; 1 when there are no boxes</returns>
        private static float UsualHeight(IEnumerable<RectangleF> boxes)
        {
            List<float> heights = boxes.Select(box => box.Height).Where(height => 0 < height).OrderBy(height => height).ToList();

            return 0 < heights.Count ? heights[heights.Count / 2] : 1;
        }

        /// <summary>
        /// Whether two boxes are on the same line: they overlap by at least half the shorter one's height.
        /// </summary>
        private static bool SameLine(RectangleF first, RectangleF second)
        {
            float overlap = Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top);

            return overlap >= 0.5f * Math.Min(first.Height, second.Height);
        }

        /// <summary>
        /// Whether two boxes share any height at all, the test for a letter carrying on a word: a comma or a period
        /// hangs below the letters before it and barely overlaps them.
        /// </summary>
        private static bool Touches(RectangleF first, RectangleF second)
        {
            return Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top) > 0;
        }

        /// <summary>
        /// A line's usual height on the page: from the average top of its words to their average bottom.
        /// </summary>
        private static RectangleF LineBand(List<PageWord> line)
        {
            float top = line.Average(word => word.Box.Top);

            return new RectangleF(0, top, 1, line.Average(word => word.Box.Bottom) - top);
        }

        /// <summary>
        /// The box around a set of words.
        /// </summary>
        private static RectangleF Bounds(List<PageWord> words)
        {
            return words.Select(word => word.Box).Aggregate(RectangleF.Union);
        }
    }
}
