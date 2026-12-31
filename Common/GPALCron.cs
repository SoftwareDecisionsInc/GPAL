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
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

namespace GenerallyPositive
{
    /// <summary>
    /// A five-field cron, read in the computer's own time zone: minute, hour, day of the month, month and day of the
    /// week. Each field takes *, a number, a range (9-16), a step (*/15, 9-16/2, 5/10) and lists of these (1,15).
    /// Months take JAN to DEC and days SUN to SAT; Sunday is 0 or 7. @hourly, @daily, @midnight, @weekly, @monthly,
    /// @yearly and @annually stand for their usual five fields.<br/>
    /// As in Unix cron, when neither day field starts with * a day matching either one runs. A time that daylight
    /// saving skips does not run. In the hour the clock repeats, a fixed time runs once, in the first pass, and a
    /// cron whose minute or hour is * or a step runs in both passes.
    /// </summary>
    internal class GPALCron
    {
        /// <summary>How far ahead NextRunAfter looks before deciding a cron names no time, enough for a 29 February</summary>
        private const int DAYS_AHEAD = 366 * 5;

        private static readonly string[] monthNames = { null, "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };
        private static readonly string[] dayNames = { "SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT" };

        private readonly bool[] minutes = new bool[60];
        private readonly bool[] hours = new bool[24];
        private readonly bool[] days = new bool[32];
        private readonly bool[] months = new bool[13];
        // 0 to 7, since 7 is Sunday too; 7 is folded into 0 once read
        private readonly bool[] weekdays = new bool[8];

        /// <summary>True when a day field starts with * or ?, so the day must match both fields rather than either</summary>
        private readonly bool starredDay;

        /// <summary>True when the minute or hour field is * or a step, so the hour the clock repeats runs in both passes, as in Unix cron; fixed times run in the first only</summary>
        private readonly bool repeatsHourly;

        /// <summary>Why the cron could not be read, or null when it was</summary>
        internal string Error { get; }

        /// <summary>
        /// Reads a cron. When it cannot be read, Error says why.
        /// </summary>
        /// <param name="expression">The cron, five fields or one of the @ names</param>
        internal GPALCron(string expression)
        {
            string text = ExpandAtName(expression?.Trim() ?? string.Empty);
            string[] fields = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

            if (5 != fields.Length)
                Error = $"Cron [{expression}] has [{fields.Length}] fields; a cron has five: minute, hour, day of the month, month and day of the week";
            else
            {
                Error = ParseField(fields[0], minutes, 0, 59, null, "minute")
                     ?? ParseField(fields[1], hours, 0, 23, null, "hour")
                     ?? ParseField(fields[2], days, 1, 31, null, "day of the month")
                     ?? ParseField(fields[3], months, 1, 12, monthNames, "month")
                     ?? ParseField(fields[4], weekdays, 0, 7, dayNames, "day of the week");

                weekdays[0] = weekdays[0] || weekdays[7];
                starredDay = true == IsStar(fields[2]) || true == IsStar(fields[4]);
                repeatsHourly = true == IsStar(fields[0]) || true == IsStar(fields[1]) || 0 <= fields[0].IndexOf('/') || 0 <= fields[1].IndexOf('/');

                if (null != Error)
                    Error = $"Cron [{expression}]: {Error}";
            }
        }

        /// <summary>The minutes the cron names, 0 to 59, for a reader that sets the timetable elsewhere</summary>
        internal int[] Minutes => Enumerable.Range(0, 60).Where(minute => minutes[minute]).ToArray();

        /// <summary>The hours the cron names, 0 to 23</summary>
        internal int[] Hours => Enumerable.Range(0, 24).Where(hour => hours[hour]).ToArray();

        /// <summary>The days of the month the cron names, 1 to 31</summary>
        internal int[] Days => Enumerable.Range(1, 31).Where(day => days[day]).ToArray();

        /// <summary>The months the cron names, 1 to 12</summary>
        internal int[] Months => Enumerable.Range(1, 12).Where(month => months[month]).ToArray();

        /// <summary>The days of the week the cron names, 0 for Sunday to 6 for Saturday</summary>
        internal int[] Weekdays => Enumerable.Range(0, 7).Where(weekday => weekdays[weekday]).ToArray();

        /// <summary>True when a day field starts with * or ?, so a day must fit both day fields and not either</summary>
        internal bool StarredDay => starredDay;

        /// <summary>
        /// The first time the cron names after the moment given.
        /// </summary>
        /// <param name="afterUtc">The moment to look after, in UTC</param>
        /// <returns>That time in UTC, or null when none comes within five years</returns>
        internal DateTime? NextRunAfter(DateTime afterUtc)
        {
            DateTime? found = null;
            DateTime today = TimeZoneInfo.ConvertTimeFromUtc(afterUtc, TimeZoneInfo.Local).Date;

            // every time of a day is looked at, not just the first, since in the hour the clock repeats a later
            // wall time can come sooner; a repeated hour never spans two dates, so the day's earliest is the answer
            for (int day = 0; null == found && DAYS_AHEAD > day; day++)
            {
                DateTime date = DateTime.SpecifyKind(today.AddDays(day), DateTimeKind.Unspecified);

                if (true == months[date.Month] && true == DayMatches(date))
                    for (int hour = 0; 24 > hour; hour++)
                        if (true == hours[hour])
                            for (int minute = 0; 60 > minute; minute++)
                                if (true == minutes[minute])
                                    foreach (DateTime utc in UtcInstantsOf(date.AddHours(hour).AddMinutes(minute)))
                                        if (utc > afterUtc && (null == found || utc < found.Value))
                                            found = utc;
            }

            return found;
        }

        /// <summary>
        /// The moments a wall time names: none when daylight saving skips it, one most of the time, and in the hour
        /// the clock repeats both, or only the first when the cron names fixed times.
        /// </summary>
        /// <param name="wallTime">The local time</param>
        /// <returns>The moments in UTC</returns>
        private IEnumerable<DateTime> UtcInstantsOf(DateTime wallTime)
        {
            List<DateTime> instants = new List<DateTime>();

            if (true == TimeZoneInfo.Local.IsAmbiguousTime(wallTime))
            {
                TimeSpan[] offsets = TimeZoneInfo.Local.GetAmbiguousTimeOffsets(wallTime);

                foreach (TimeSpan offset in offsets)
                    instants.Add(DateTime.SpecifyKind(wallTime - offset, DateTimeKind.Utc));

                instants.Sort();

                if (false == repeatsHourly)
                    instants.RemoveRange(1, instants.Count - 1);
            }
            else if (false == TimeZoneInfo.Local.IsInvalidTime(wallTime))
                instants.Add(TimeZoneInfo.ConvertTimeToUtc(wallTime, TimeZoneInfo.Local));

            return instants;
        }

        /// <summary>
        /// Whether the day fields allow a date: both must when either starts with *, and either one may otherwise.
        /// </summary>
        /// <param name="date">The date</param>
        /// <returns>True when the cron runs on that date</returns>
        private bool DayMatches(DateTime date)
        {
            bool dayOfMonth = days[date.Day];
            bool dayOfWeek = weekdays[(int)date.DayOfWeek];

            return true == starredDay ? dayOfMonth && dayOfWeek : dayOfMonth || dayOfWeek;
        }

        /// <summary>
        /// Whether a field starts with * or ?, which Unix cron reads as not restricting the day.
        /// </summary>
        /// <param name="field">The field</param>
        /// <returns>True when it starts with * or ?</returns>
        private static bool IsStar(string field)
        {
            return true == field.StartsWith("*", StringComparison.Ordinal) || true == field.StartsWith("?", StringComparison.Ordinal);
        }

        /// <summary>
        /// Turns an @ name into its five fields; anything else comes back as it is.
        /// </summary>
        /// <param name="text">The cron</param>
        /// <returns>The five fields</returns>
        private static string ExpandAtName(string text)
        {
            string lower = text.ToLowerInvariant();

            return "@yearly" == lower || "@annually" == lower ? "0 0 1 1 *"
                 : "@monthly" == lower ? "0 0 1 * *"
                 : "@weekly" == lower ? "0 0 * * 0"
                 : "@daily" == lower || "@midnight" == lower ? "0 0 * * *"
                 : "@hourly" == lower ? "0 * * * *"
                 : text;
        }

        /// <summary>
        /// Reads one field into the values it allows.
        /// </summary>
        /// <param name="field">The field's text</param>
        /// <param name="allowed">Set true at each value the field allows</param>
        /// <param name="min">The smallest value the field takes</param>
        /// <param name="max">The largest value the field takes</param>
        /// <param name="names">Names for the values, by value, or null</param>
        /// <param name="label">The field's name, for the error</param>
        /// <returns>Why the field could not be read, or null when it was</returns>
        private static string ParseField(string field, bool[] allowed, int min, int max, string[] names, string label)
        {
            string error = null;

            foreach (string part in field.Split(','))
            {
                string range = part;
                int step = 1;
                int low = min;
                int high = max;
                int slash = part.IndexOf('/');

                if (0 <= slash)
                {
                    range = part.Substring(0, slash);
                    if (false == int.TryParse(part.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out step) || 0 >= step)
                        error = error ?? $"the {label} field's step in [{part}] is not a whole number above zero";
                }

                if ("*" != range && "?" != range)
                {
                    int dash = range.IndexOf('-');

                    if (false == TryParseFieldValue(0 <= dash ? range.Substring(0, dash) : range, names, out low))
                        error = error ?? $"the {label} field's [{part}] is not a number or a name";
                    else if (0 <= dash && false == TryParseFieldValue(range.Substring(dash + 1), names, out high))
                        error = error ?? $"the {label} field's [{part}] is not a number or a name";
                    else if (0 > dash)
                        // 5/10 runs from 5 to the end; 5 alone is just 5
                        high = 0 <= slash ? max : low;
                }

                if (null == error && (min > low || max < high))
                    error = $"the {label} field's [{part}] is outside [{min}] to [{max}]";
                else if (null == error && low > high)
                    error = $"the {label} field's range [{part}] runs backward; write it low to high";

                if (null == error)
                    for (int value = low; value <= high; value += step)
                        allowed[value] = true;
            }

            return error;
        }

        /// <summary>
        /// Reads a value as a number, or as one of the names given.
        /// </summary>
        /// <param name="text">The value's text</param>
        /// <param name="names">Names for the values, by value, or null</param>
        /// <param name="value">The value read</param>
        /// <returns>True when it was read</returns>
        private static bool TryParseFieldValue(string text, string[] names, out int value)
        {
            bool read = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

            if (false == read && null != names)
            {
                value = Array.FindIndex(names, name => true == string.Equals(name, text, StringComparison.OrdinalIgnoreCase));
                read = 0 <= value;
            }

            return read;
        }
    }
}
