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
using System.Threading;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// Runs a callback on a timetable while the program runs: every so often with WithEvery, or at the times a cron
    /// names with WithCron. A schedule takes one or the other.<br/>
    /// The callback runs off the form's thread, so a long check never freezes the form. When a run is still going at
    /// the next time, that time is skipped. A time missed while the computer slept runs once when it wakes.
    /// </summary>
    /// <example>
    /// <code>
    /// static IGPALSchedule schedule = GPAL.Schedule
    ///     .WithEvery(TimeSpan.FromMinutes(15))
    ///     .WithRunAtStart(true)
    ///     .WithCallback(CheckFilings)
    ///     .ToGPALObject();
    ///
    /// schedule.Start();
    /// </code>
    /// </example>
    public class GPALSchedule : IGPALSchedule, IAllowScheduleTiming, IAllowScheduleSettings
    {
        /// <summary>The longest the timer waits before looking at the clock again, so a clock set back or forward, or a sleep, is caught within a minute</summary>
        private const int MAX_WAIT_MS = 60_000;

        /// <summary>The time between runs set by WithEvery; zero when it is not used</summary>
        private TimeSpan every = TimeSpan.Zero;

        /// <summary>The cron set by WithCron; null when it is not used</summary>
        private GPALCron cron;

        /// <summary>What the schedule runs on, for its messages</summary>
        private string timing = "nothing";

        private bool runAtStart;
        private EventHandler callback;

        /// <summary>Held while the timer and the next run time are read or changed</summary>
        private readonly object gate = new object();

        private Timer timer;

        /// <summary>Made new by each Start, so a timer call left over from before a Stop does nothing</summary>
        private object token;

        /// <summary>The next time to run, in UTC; null when the schedule is not running</summary>
        private DateTime? nextRunUtc;

        /// <summary>1 while the callback runs</summary>
        private int running;

        internal GPALSchedule()
        { }

        /// <summary>
        /// Returns this schedule, so it can be started and stopped.
        /// </summary>
        /// <returns>This schedule</returns>
        public IGPALSchedule ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// Runs the schedule every so often, counted from Start.
        /// </summary>
        /// <param name="interval">The time between runs, more than zero</param>
        /// <returns>Fluent interface for the rest of the schedule</returns>
        public IAllowScheduleSettings WithEvery(TimeSpan interval)
        {
            timing = $"every {interval}";

            if (TimeSpan.Zero >= interval)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"WithEvery was given [{interval}]; the time between runs must be more than zero, so the schedule will not start", this, GPALObjectType.Other);
            else
                every = interval;

            return this;
        }
        /// <summary>
        /// Runs the schedule at the times a cron names, in the computer's own time zone: minute, hour, day of the
        /// month, month and day of the week. "*/15 9-16 * * 1-5" is every 15 minutes from 9 to 4:45 on weekdays.<br/>
        /// Each field takes *, a number, a range (9-16), a step (*/15) and lists (1,15); months take JAN to DEC and days
        /// SUN to SAT. @hourly, @daily, @weekly, @monthly and @yearly work too. A time that daylight saving skips does
        /// not run. In the hour the clock repeats, a fixed time runs once and a cron whose minute or hour is * or a step
        /// runs in both passes.
        /// </summary>
        /// <param name="cronExpression">The cron</param>
        /// <returns>Fluent interface for the rest of the schedule</returns>
        public IAllowScheduleSettings WithCron(string cronExpression)
        {
            GPALCron read = new GPALCron(cronExpression);

            timing = $"cron {cronExpression}";

            if (null != read.Error)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"{read.Error}, so the schedule will not start", this, GPALObjectType.Other);
            else if (null == read.NextRunAfter(DateTime.UtcNow))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Cron [{cronExpression}] names no time in the next five years, so the schedule will not start", this, GPALObjectType.Other);
            else
                cron = read;

            return this;
        }
        /// <summary>
        /// Runs the callback once as soon as Start is called, then on the timetable. Without it the first run waits for
        /// the first time due.
        /// </summary>
        /// <param name="runAtStart">True to run at Start</param>
        /// <returns>Fluent interface for the rest of the schedule</returns>
        public IAllowScheduleSettings WithRunAtStart(bool runAtStart = true)
        {
            this.runAtStart = runAtStart;

            return this;
        }
        /// <summary>
        /// The handler run at each time, off the form's thread. The sender is the schedule. A later call replaces it.
        /// An exception it throws is published and the schedule keeps running.
        /// </summary>
        /// <param name="handler">The handler</param>
        /// <returns>Fluent interface for the rest of the schedule</returns>
        public IAllowScheduleSettings WithCallback(EventHandler handler)
        {
            callback = handler;

            return this;
        }
        /// <summary>
        /// The next time the callback runs, in the computer's own time; null when the schedule is not running.
        /// </summary>
        public DateTime? NextRun
        {
            get
            {
                lock (gate)
                    return nextRunUtc?.ToLocalTime();
            }
        }
        /// <summary>
        /// Starts the schedule. It runs until Stop or the end of the program; a program with no form must keep running
        /// for it, with the tray's ShowDialog for one.
        /// </summary>
        /// <returns>Fluent interface to stop the schedule</returns>
        public IAllowScheduleActions Start()
        {
            GPALEventType eventType = GPALEventType.INFO;
            string message;

            lock (gate)
            {
                if (null != timer)
                {
                    eventType = GPALEventType.WARNING;
                    message = $"Schedule [{timing}] is already running";
                }
                else if (TimeSpan.Zero >= every && null == cron)
                {
                    eventType = GPALEventType.ERROR;
                    message = $"Schedule [{timing}] has no usable time to run at, so it did not start";
                }
                else if (null == callback)
                {
                    eventType = GPALEventType.ERROR;
                    message = $"Schedule [{timing}] has no callback to run, so it did not start. Add one with WithCallback";
                }
                else
                {
                    DateTime now = DateTime.UtcNow;
                    object mine = new object();

                    token = mine;
                    nextRunUtc = true == runAtStart ? now
                               : null != cron ? cron.NextRunAfter(now)
                               : OneIntervalAfter(now);
                    timer = new Timer(state => OnTimer(mine), null, Timeout.Infinite, Timeout.Infinite);
                    ArmTimer();
                    message = $"Schedule [{timing}] started, first run at [{nextRunUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss}]";
                }
            }

            GPAL.PublishSimpleEvent(eventType, message, this, GPALObjectType.Other);

            return this;
        }
        /// <summary>
        /// Stops the schedule. A run already going finishes. Start begins it again.
        /// </summary>
        /// <returns>Fluent interface to start the schedule again</returns>
        public IAllowScheduleActions Stop()
        {
            bool stopped = false;

            lock (gate)
            {
                if (null != timer)
                {
                    timer.Dispose();
                    timer = null;
                    token = null;
                    nextRunUtc = null;
                    stopped = true;
                }
            }

            if (true == stopped)
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Schedule [{timing}] stopped", this, GPALObjectType.Other);
            else
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Schedule [{timing}] was not running", this, GPALObjectType.Other);

            return this;
        }
        /// <summary>
        /// Sets the timer for the next run, or for a minute from now when that is further off. Called inside the gate.
        /// </summary>
        private void ArmTimer()
        {
            if (null != timer && null != nextRunUtc)
            {
                double wait = Math.Ceiling((nextRunUtc.Value - DateTime.UtcNow).TotalMilliseconds);

                timer.Change((long)Math.Max(0, Math.Min(MAX_WAIT_MS, wait)), Timeout.Infinite);
            }
        }
        /// <summary>
        /// The timer went off: run when the time is due, and set the timer again either way.
        /// </summary>
        /// <param name="mine">The token of the Start that made the timer</param>
        private void OnTimer(object mine)
        {
            bool due = false;
            DateTime? next = null;

            lock (gate)
            {
                if (mine == token && null != nextRunUtc)
                {
                    DateTime now = DateTime.UtcNow;

                    if (now >= nextRunUtc.Value)
                    {
                        due = true;
                        // times missed while the computer slept are passed over, so the run happens once
                        nextRunUtc = null != cron ? cron.NextRunAfter(now)
                                   : OneIntervalAfter(nextRunUtc.Value) > now ? OneIntervalAfter(nextRunUtc.Value)
                                   : OneIntervalAfter(now);
                    }
                    // the clock was set back: a cron looks again from the new time, and an interval waits no
                    // more than one interval
                    else if (null != cron)
                        nextRunUtc = cron.NextRunAfter(now);
                    else if (nextRunUtc.Value > OneIntervalAfter(now))
                        nextRunUtc = OneIntervalAfter(now);

                    ArmTimer();
                    next = nextRunUtc;
                }
            }

            if (true == due)
                RunCallback(mine, next);
        }
        /// <summary>
        /// One interval after a moment, or the last moment there is when that would pass it.
        /// </summary>
        /// <param name="fromUtc">The moment, in UTC</param>
        /// <returns>The moment one interval later, in UTC</returns>
        private DateTime OneIntervalAfter(DateTime fromUtc)
        {
            return DateTime.MaxValue - fromUtc < every ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc) : fromUtc + every;
        }
        /// <summary>
        /// Runs the callback, unless the last run is still going.
        /// </summary>
        /// <param name="mine">The token of the Start that made the timer</param>
        /// <param name="next">The time after this run, in UTC, for the message</param>
        private void RunCallback(object mine, DateTime? next)
        {
            string after = $"[{next?.ToLocalTime():yyyy-MM-dd HH:mm:ss}]";
            bool current;

            // a Stop since the timer went off means no run
            lock (gate)
                current = mine == token;

            if (true == current && 0 != Interlocked.CompareExchange(ref running, 1, 0))
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Schedule [{timing}] skipped a run because the last one is still going; next run at {after}", this, GPALObjectType.Other);
            else if (true == current)
            {
                try
                {
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Schedule [{timing}] running; next run at {after}", this, GPALObjectType.Other);
                    callback(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Schedule [{timing}] callback failed; the schedule keeps running", this, GPALObjectType.Other, ex);
                }
                finally
                {
                    Interlocked.Exchange(ref running, 0);
                }
            }
        }
    }
}
