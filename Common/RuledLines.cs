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
using System.Linq;
using System.Runtime.InteropServices;

namespace GenerallyPositive
{
    /// <summary>
    /// The ruled lines of a printed form: where its rows and columns are separated, across and down the page.
    /// </summary>
    internal class RuledGrid
    {
        /// <summary>The heights of the lines across the page, top to bottom; a row lies between each two.</summary>
        public List<float> Rows { get; set; } = new List<float>();

        /// <summary>The positions of the lines down the page, left to right; a column lies between each two.</summary>
        public List<float> Columns { get; set; } = new List<float>();

        /// <summary>Which pixels of the picture are ink, by x then y, for finding marks in cells.</summary>
        public bool[,] Ink { get; set; }
    }

    /// <summary>
    /// Finds the ruled lines of a printed form on a scan of it. A line is a long run of dark pixels: across the
    /// page for a row line, down it for a column line. A scanned line has breaks in it, so short breaks do not
    /// end a run, and a line a few pixels thick is one line.
    /// </summary>
    internal static class RuledLines
    {
        // a line across is at least this share of the page's width; a line down at least this share of its height,
        // which is longer than any letter
        private const float MIN_ACROSS = 0.25f;
        private const float MIN_DOWN = 0.05f;

        // a break in a scanned line this many pixels long or shorter does not end it
        private const int MAX_BREAK = 4;

        // lines this many pixels apart or closer are one thick line
        private const int SAME_LINE = 3;

        // a line down the page is a column line when it crosses at least this many lines across it
        private const int MIN_CROSSED = 3;

        // a pixel darker than this, 0 to 255, is ink
        private const int INK = 128;

        // a cell is looked at this far in from its lines, a share of its smaller side but at least MARK_MARGIN
        // pixels, so the lines, their scanned edges and a line scanned a little aslant do not count as a mark; an x
        // or a check mark still crosses the middle of its box
        private const float MARK_INSET = 0.2f;
        private const int MARK_MARGIN = 4;

        // a cell is marked when at least this share of what is inside it is ink, and at least MARK_PIXELS pixels;
        // an x or a check mark is about a tenth of its box, a speck of dirt far less
        private const float MARK_SHARE = 0.02f;
        private const int MARK_PIXELS = 25;

        // a mark's ink is no more than this many times as tall as it is wide, or as wide as it is tall
        private const float MARK_SHAPE = 3f;

        /// <summary>
        /// The ruled lines on a picture.
        /// </summary>
        /// <param name="picture">The picture, black and white or not</param>
        /// <returns>The lines; a row list with fewer than two lines means the picture has no ruled table</returns>
        internal static RuledGrid FindRuledGrid(Bitmap picture)
        {
            RuledGrid retVal = new RuledGrid();
            bool[,] ink = InkMask(picture);
            int width = ink.GetLength(0);
            int height = ink.GetLength(1);

            retVal.Rows = MergeNearbyLines(Enumerable.Range(0, height).Where(y => LongestRun(x => ink[x, y], width, out int _) >= MIN_ACROSS * width));

            // a column line runs through the rows, so it crosses lines across the page; a heading printed on its
            // side is a long run of ink too, but it stays between two of them. A scanned line can be broken, so
            // every long run down it counts toward the lines it crosses
            List<float> rows = retVal.Rows;
            retVal.Columns = MergeNearbyLines(Enumerable.Range(0, width).Where(x =>
            {
                List<(int Start, int End)> runs = Runs(y => ink[x, y], height).Where(run => run.End - run.Start + 1 >= MIN_DOWN * height).ToList();

                return 0 < runs.Count
                    && MIN_CROSSED <= rows.Count(row => runs.Any(run => row >= run.Start - SAME_LINE && row <= run.End + SAME_LINE));
            }));
            retVal.Ink = ink;

            return retVal;
        }

        /// <summary>
        /// Whether a cell between ruled lines has a mark in it: enough ink inside it, away from its lines, and that
        /// ink in a compact patch, about as tall as it is wide, the way an x or a check is. A heading printed on its
        /// side is a tall, narrow strip and is not a mark.
        /// </summary>
        /// <param name="grid">The ruled lines, with the picture's ink</param>
        /// <param name="cell">The cell, from line to line</param>
        /// <returns>True when the cell is marked</returns>
        internal static bool IsMarked(RuledGrid grid, RectangleF cell)
        {
            int inset = Math.Max(MARK_MARGIN, (int)(MARK_INSET * Math.Min(cell.Width, cell.Height)));
            int left = Math.Max(0, (int)cell.Left + inset);
            int right = Math.Min(grid.Ink.GetLength(0), (int)cell.Right - inset);
            int top = Math.Max(0, (int)cell.Top + inset);
            int bottom = Math.Min(grid.Ink.GetLength(1), (int)cell.Bottom - inset);
            int inked = 0;
            int inkLeft = int.MaxValue;
            int inkRight = int.MinValue;
            int inkTop = int.MaxValue;
            int inkBottom = int.MinValue;

            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                    if (true == grid.Ink[x, y])
                    {
                        inked++;
                        inkLeft = Math.Min(inkLeft, x);
                        inkRight = Math.Max(inkRight, x);
                        inkTop = Math.Min(inkTop, y);
                        inkBottom = Math.Max(inkBottom, y);
                    }

            float tall = 0 < inked ? (float)(inkBottom - inkTop + 1) / (inkRight - inkLeft + 1) : 0;

            return MARK_PIXELS <= inked
                && MARK_SHARE * Math.Max(1, (right - left) * (bottom - top)) <= inked
                && 1 / MARK_SHAPE <= tall && tall <= MARK_SHAPE;
        }

        /// <summary>
        /// The runs of ink along a row or a column, short breaks included.
        /// </summary>
        /// <param name="isInk">Whether the pixel at a position along the row or column is ink</param>
        /// <param name="length">How many pixels the row or column has</param>
        /// <returns>Each run's first and last pixel</returns>
        private static List<(int Start, int End)> Runs(Func<int, bool> isInk, int length)
        {
            List<(int Start, int End)> retVal = new List<(int Start, int End)>();
            int start = -1;
            int lastInk = -1;

            for (int at = 0; at < length; at++)
                if (true == isInk(at))
                {
                    if (0 <= start && at - lastInk > MAX_BREAK + 1)
                    {
                        retVal.Add((start, lastInk));
                        start = -1;
                    }

                    if (0 > start)
                        start = at;

                    lastInk = at;
                }

            if (0 <= start)
                retVal.Add((start, lastInk));

            return retVal;
        }

        /// <summary>
        /// The longest run of ink along a row or a column, short breaks included.
        /// </summary>
        /// <param name="isInk">Whether the pixel at a position along the row or column is ink</param>
        /// <param name="length">How many pixels the row or column has</param>
        /// <param name="longestStart">Receives where the longest run starts</param>
        /// <returns>The run's length in pixels</returns>
        private static int LongestRun(Func<int, bool> isInk, int length, out int longestStart)
        {
            int retVal = 0;
            int start = -1;
            int lastInk = -1;

            longestStart = 0;

            for (int at = 0; at < length; at++)
                if (true == isInk(at))
                {
                    if (0 > start || at - lastInk > MAX_BREAK + 1)
                        start = at;

                    lastInk = at;

                    if (lastInk - start + 1 > retVal)
                    {
                        retVal = lastInk - start + 1;
                        longestStart = start;
                    }
                }

            return retVal;
        }

        /// <summary>
        /// Positions next to each other, the pixel rows or columns of one thick line, made into one line at their
        /// middle.
        /// </summary>
        private static List<float> MergeNearbyLines(IEnumerable<int> positions)
        {
            List<float> retVal = new List<float>();
            List<int> line = new List<int>();

            foreach (int position in positions)
            {
                if (0 < line.Count && position - line[line.Count - 1] > SAME_LINE)
                {
                    retVal.Add((float)line.Average());
                    line.Clear();
                }

                line.Add(position);
            }

            if (0 < line.Count)
                retVal.Add((float)line.Average());

            return retVal;
        }

        /// <summary>
        /// Which pixels of a picture are ink.
        /// </summary>
        /// <returns>True for ink, by x then y</returns>
        private static bool[,] InkMask(Bitmap picture)
        {
            bool[,] retVal = new bool[picture.Width, picture.Height];

            // drawn into 32-bit color first, so every pixel format reads the same way
            using (Bitmap color = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics graphics = Graphics.FromImage(color))
                {
                    graphics.Clear(Color.White);
                    graphics.DrawImage(picture, 0, 0, picture.Width, picture.Height);
                }

                BitmapData data = color.LockBits(new Rectangle(0, 0, color.Width, color.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] pixels = new byte[data.Stride * data.Height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                color.UnlockBits(data);

                for (int y = 0; y < color.Height; y++)
                    for (int x = 0; x < color.Width; x++)
                    {
                        int at = y * data.Stride + x * 4;
                        retVal[x, y] = (pixels[at] + pixels[at + 1] + pixels[at + 2]) / 3 < INK;
                    }
            }

            return retVal;
        }
    }
}
