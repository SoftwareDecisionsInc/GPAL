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
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.CSharp.RuntimeBinder;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// A task in Windows Task Scheduler that starts a program with a command line of its own: at the times a cron
    /// names with WithCron, once at a date and time with WithRunAt(DateTime), or when the user logs on or the computer
    /// starts with WithRunAt(RunAt). The task runs whether or not the program that set it is running. A time missed
    /// while the computer was off or asleep runs as soon as Windows can after. Register sets the task, Remove takes it
    /// away, and GetTasks gives the tasks whose names start with a name. Nothing is written to the user's profile.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.WindowsTask
    ///     .WithName("Nightly report")
    ///     .WithProgram(@"C:\Tools\Report.exe")
    ///     .WithArguments("--quiet")
    ///     .WithCron("0 7 * * 1-5")
    ///     .Register();
    /// </code>
    /// </example>
    public class GPALWindowsTask : IGPALWindowsTask, IAllowWindowsTaskName, IAllowWindowsTaskSettings
    {
        // Task Scheduler's numbers for what is set below
        private const int TASK_TRIGGER_TIME = 1;
        private const int TASK_TRIGGER_DAILY = 2;
        private const int TASK_TRIGGER_WEEKLY = 3;
        private const int TASK_TRIGGER_MONTHLY = 4;
        private const int TASK_TRIGGER_MONTHLYDOW = 5;
        private const int TASK_TRIGGER_BOOT = 8;
        private const int TASK_TRIGGER_LOGON = 9;
        private const int TASK_ACTION_EXEC = 0;
        private const int TASK_CREATE_OR_UPDATE = 6;
        private const int TASK_LOGON_S4U = 2;
        private const int TASK_LOGON_INTERACTIVE_TOKEN = 3;
        private const int TASK_INSTANCES_IGNORE_NEW = 2;
        private const int TASK_RUNLEVEL_LUA = 0;
        private const int TASK_PRIORITY_NORMAL = 4;
        private const int FILE_NOT_FOUND = unchecked((int)0x80070002);
        private const int ACCESS_DENIED = unchecked((int)0x80070005);

        /// <summary>The most triggers Task Scheduler takes in one task</summary>
        private const int MAX_TRIGGERS = 48;

        /// <summary>Every day of the month, as Task Scheduler's mask</summary>
        private const int EVERY_DAY_OF_MONTH = 0x7FFFFFFF;

        /// <summary>The first four weeks of the month, as Task Scheduler's mask; the last week is set beside it</summary>
        private const int FIRST_FOUR_WEEKS = 15;

        /// <summary>How long after logon or start the program waits, so the network and the desktop are up</summary>
        private const string DELAY = "PT30S";

        /// <summary>One trigger of the task: its kind, the time of day or the one time it runs at, and the days and months it runs on</summary>
        private class TaskTrigger
        {
            internal int Kind { get; set; }
            internal int Hour { get; set; }
            internal int Minute { get; set; }
            internal DateTime Once { get; set; }
            internal int DaysOfWeek { get; set; }
            internal int DaysOfMonth { get; set; }
            internal int Months { get; set; }
        }

        private string name = string.Empty;
        private string program = string.Empty;
        private string arguments = string.Empty;
        private string description = string.Empty;

        /// <summary>The triggers set by WithCron or WithRunAt; empty when no time is set or the time given could not be used</summary>
        private List<TaskTrigger> triggers = new List<TaskTrigger>();

        /// <summary>When the task runs, for its messages</summary>
        private string timing = string.Empty;

        /// <summary>True when the task starts with no desktop, as it does when the computer starts</summary>
        private bool unseen;

        private DateTime? nextRun;

        internal GPALWindowsTask()
        { }

        /// <summary>
        /// Returns this task, so it can be registered and removed later.
        /// </summary>
        /// <returns>This task</returns>
        public IGPALWindowsTask ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// The task's name in Task Scheduler, where it is listed at the top level of the Task Scheduler Library. For
        /// GetTasks it is the start of the names to look for. A \ in a name would put the task in a folder, so
        /// Register refuses it, and Windows refuses / : * ? " &lt; &gt; and | in a name.
        /// </summary>
        /// <param name="name">The name</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithName(string name)
        {
            this.name = name ?? string.Empty;

            return this;
        }
        /// <summary>
        /// The program the task starts. It starts in the program's own folder.
        /// </summary>
        /// <param name="program">The program's file; a path string converts on its own</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithProgram(GPALFile program)
        {
            this.program = program?.Filename ?? string.Empty;

            return this;
        }
        /// <summary>
        /// The command line the program is started with, after its own name. Without it the program starts with none.
        /// </summary>
        /// <param name="arguments">The command line</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithArguments(string arguments)
        {
            this.arguments = arguments ?? string.Empty;

            return this;
        }
        /// <summary>
        /// What Task Scheduler shows as the task's description.
        /// </summary>
        /// <param name="description">The description</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithDescription(string description)
        {
            this.description = description ?? string.Empty;

            return this;
        }
        /// <summary>
        /// Runs the task at the times a cron names, in the computer's own time zone: minute, hour, day of the month,
        /// month and day of the week, read as GPAL.Schedule reads them. "0 7 * * 1-5" is 7:00 on weekdays. Each time of
        /// day is one trigger in Task Scheduler, which takes 48 in a task, so a cron that names more is refused. A
        /// cron that asks for a day of the month and a day of the week together, with one of them a step such as
        /// */2, is refused as well, since Task Scheduler has no trigger for it. It replaces a time set before.
        /// </summary>
        /// <param name="cronExpression">The cron</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithCron(string cronExpression)
        {
            GPALCron read = new GPALCron(cronExpression);

            triggers = new List<TaskTrigger>();
            unseen = false;
            timing = $"cron {cronExpression}";

            if (null != read.Error)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"{read.Error}, so the task will not be registered", this, GPALObjectType.Other);
            else
            {
                List<TaskTrigger> days = new List<TaskTrigger>();
                bool everyDay = 31 == read.Days.Length;
                bool everyWeekday = 7 == read.Weekdays.Length;
                bool everyMonth = 12 == read.Months.Length;
                int months = read.Months.Sum(month => 1 << (month - 1));
                int daysOfMonth = read.Days.Sum(day => 1 << (day - 1));
                int daysOfWeek = read.Weekdays.Sum(weekday => 1 << weekday);

                // every day: both day fields name every day, or as in cron either one does when neither starts with *
                if ((true == everyDay && true == everyWeekday) || (false == read.StarredDay && (true == everyDay || true == everyWeekday)))
                    days.Add(true == everyMonth
                        ? new TaskTrigger { Kind = TASK_TRIGGER_DAILY }
                        : new TaskTrigger { Kind = TASK_TRIGGER_MONTHLY, DaysOfMonth = EVERY_DAY_OF_MONTH, Months = months });
                else if (false == everyDay && false == everyWeekday && true == read.StarredDay)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Cron [{cronExpression}] asks for days that fit its day of the month and its day of the week together, which Task Scheduler has no trigger for, so the task will not be registered", this, GPALObjectType.Other);
                else
                {
                    // as in cron, a day that fits either field runs when both are given
                    if (false == everyDay)
                        days.Add(new TaskTrigger { Kind = TASK_TRIGGER_MONTHLY, DaysOfMonth = daysOfMonth, Months = months });

                    if (false == everyWeekday)
                        days.Add(true == everyMonth
                            ? new TaskTrigger { Kind = TASK_TRIGGER_WEEKLY, DaysOfWeek = daysOfWeek }
                            : new TaskTrigger { Kind = TASK_TRIGGER_MONTHLYDOW, DaysOfWeek = daysOfWeek, Months = months });
                }

                int count = days.Count * read.Hours.Length * read.Minutes.Length;

                if (MAX_TRIGGERS < count)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Cron [{cronExpression}] names [{read.Hours.Length * read.Minutes.Length}] times of day, which takes [{count}] triggers; Task Scheduler takes [{MAX_TRIGGERS}] in a task, so the task will not be registered", this, GPALObjectType.Other);
                else
                    // one trigger for each time of day
                    triggers = days.SelectMany(day => read.Hours.SelectMany(hour => read.Minutes.Select(minute => new TaskTrigger
                    {
                        Kind = day.Kind,
                        DaysOfWeek = day.DaysOfWeek,
                        DaysOfMonth = day.DaysOfMonth,
                        Months = day.Months,
                        Hour = hour,
                        Minute = minute,
                    }))).ToList();
            }

            return this;
        }
        /// <summary>
        /// Runs the task once, at the date and time given, on the user's desktop while the user is logged on. A time
        /// already past is refused. It replaces a time set before.
        /// </summary>
        /// <param name="at">When, in this computer's time, a UTC time taken to it; seconds are kept, smaller parts dropped</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithRunAt(DateTime at)
        {
            // a UTC time is taken to this computer's, which is how Task Scheduler reads it
            DateTime local = DateTimeKind.Utc == at.Kind ? at.ToLocalTime() : at;
            DateTime when = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Local);

            triggers = new List<TaskTrigger>();
            unseen = false;
            timing = when.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

            if (DateTime.Now >= when)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"WithRunAt was given [{when:yyyy-MM-dd HH:mm:ss}], which has passed, so the task will not be registered", this, GPALObjectType.Other);
            else
                triggers.Add(new TaskTrigger { Kind = TASK_TRIGGER_TIME, Once = when });

            return this;
        }
        /// <summary>
        /// Runs the task when the user logs on, with RunAt.Logon, or when the computer starts, before anyone logs on
        /// and with no desktop, with RunAt.WindowsStart, which needs the program that registers it run as
        /// administrator. Either starts the program 30 seconds after, so the network is up. RunAt.Never and
        /// RunAt.Scheduled name no time here and are refused. It replaces a time set before.
        /// </summary>
        /// <param name="runAt">RunAt.Logon or RunAt.WindowsStart</param>
        /// <returns>Fluent interface for the rest of the task</returns>
        public IAllowWindowsTaskSettings WithRunAt(RunAt runAt)
        {
            triggers = new List<TaskTrigger>();
            unseen = RunAt.WindowsStart == runAt;
            timing = runAt.ToString();

            if (RunAt.Logon == runAt || RunAt.WindowsStart == runAt)
                triggers.Add(new TaskTrigger { Kind = RunAt.Logon == runAt ? TASK_TRIGGER_LOGON : TASK_TRIGGER_BOOT });
            else
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"WithRunAt was given [{runAt}], which names no time for a task; it takes RunAt.Logon or RunAt.WindowsStart, so the task will not be registered", this, GPALObjectType.Other);

            return this;
        }
        /// <summary>
        /// The task's name.
        /// </summary>
        public string Name => name;
        /// <summary>
        /// The program the task starts.
        /// </summary>
        public string Program => program;
        /// <summary>
        /// The command line the program is started with.
        /// </summary>
        public string Arguments => arguments;
        /// <summary>
        /// The task's description.
        /// </summary>
        public string Description => description;
        /// <summary>
        /// The next time Windows runs the task, in the computer's own time, as Task Scheduler gave it when the task
        /// was registered or read by GetTasks; null when it has none or the task was neither registered nor read.
        /// </summary>
        public DateTime? NextRun => nextRun;
        /// <summary>
        /// Sets the task in Task Scheduler, for the user running the program. A task already there by that name is
        /// replaced. A task with no name, no program or no time that could be used, or whose one time has passed since
        /// it was set, is not registered, and an ERROR says which.
        /// </summary>
        /// <returns>Fluent interface to remove the task or read it</returns>
        public IAllowWindowsTaskActions Register()
        {
            int logonType = true == unseen ? TASK_LOGON_S4U : TASK_LOGON_INTERACTIVE_TOKEN;
            dynamic service = null;

            if (0 == name.Trim().Length)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "The Windows task has no name, WithName, so it was not registered", this, GPALObjectType.Other);
            else if (true == name.Contains("\\"))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows task [{name}] has a \\ in its name, which would put it in a folder, so it was not registered", this, GPALObjectType.Other);
            else if (0 == program.Trim().Length)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows task [{name}] has no program, WithProgram, so it was not registered", this, GPALObjectType.Other);
            else if (0 == triggers.Count)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows task [{name}] has no time it can run at, WithCron or WithRunAt, so it was not registered", this, GPALObjectType.Other);
            else if (true == triggers.Any(trigger => TASK_TRIGGER_TIME == trigger.Kind && DateTime.Now >= trigger.Once))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows task [{name}] was to run once at [{timing}], which has passed, so it was not registered", this, GPALObjectType.Other);
            else
                try
                {
                    string user = WindowsIdentity.GetCurrent().Name;

                    service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                    service.Connect();

                    dynamic folder = service.GetFolder("\\");
                    dynamic definition = service.NewTask(0);

                    definition.RegistrationInfo.Description = description;
                    definition.Settings.DisallowStartIfOnBatteries = false;
                    definition.Settings.StopIfGoingOnBatteries = false;
                    // the default stops a task after three days; what it starts runs until it is done
                    definition.Settings.ExecutionTimeLimit = "PT0S";
                    definition.Settings.MultipleInstances = TASK_INSTANCES_IGNORE_NEW;
                    // the default, 7, starts the program and the browsers it opens below normal
                    definition.Settings.Priority = TASK_PRIORITY_NORMAL;
                    // a time missed while the computer was off or asleep runs as soon as Windows can after
                    definition.Settings.StartWhenAvailable = true;

                    foreach (TaskTrigger trigger in triggers)
                    {
                        dynamic start = definition.Triggers.Create(trigger.Kind);

                        if (TASK_TRIGGER_LOGON == trigger.Kind || TASK_TRIGGER_BOOT == trigger.Kind)
                            start.Delay = DELAY;
                        else
                        {
                            // a time of day first applies the next time the clock reads it, counted from now
                            DateTime today = DateTime.Today.AddHours(trigger.Hour).AddMinutes(trigger.Minute);
                            DateTime first = TASK_TRIGGER_TIME == trigger.Kind ? trigger.Once : today > DateTime.Now ? today : today.AddDays(1);

                            // Task Scheduler's own form of a time, which its XML keeps as given
                            start.StartBoundary = first.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                        }

                        if (TASK_TRIGGER_LOGON == trigger.Kind)
                            start.UserId = user;
                        else if (TASK_TRIGGER_DAILY == trigger.Kind)
                            start.DaysInterval = (short)1;
                        else if (TASK_TRIGGER_WEEKLY == trigger.Kind)
                        {
                            start.DaysOfWeek = (short)trigger.DaysOfWeek;
                            start.WeeksInterval = (short)1;
                        }
                        else if (TASK_TRIGGER_MONTHLY == trigger.Kind)
                        {
                            start.DaysOfMonth = trigger.DaysOfMonth;
                            start.MonthsOfYear = (short)trigger.Months;
                        }
                        else if (TASK_TRIGGER_MONTHLYDOW == trigger.Kind)
                        {
                            start.DaysOfWeek = (short)trigger.DaysOfWeek;
                            start.WeeksOfMonth = (short)FIRST_FOUR_WEEKS;
                            start.RunOnLastWeekOfMonth = true;
                            start.MonthsOfYear = (short)trigger.Months;
                        }
                    }

                    definition.Principal.UserId = user;
                    // it runs on the user's desktop while the user is logged on; when the computer starts it runs as the
                    // user with no desktop and no password stored
                    definition.Principal.LogonType = logonType;
                    definition.Principal.RunLevel = TASK_RUNLEVEL_LUA;

                    dynamic action = definition.Actions.Create(TASK_ACTION_EXEC);
                    action.Path = program;
                    action.Arguments = arguments;
                    action.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(program));

                    dynamic registered = folder.RegisterTaskDefinition(name, definition, TASK_CREATE_OR_UPDATE, user, null, logonType);

                    nextRun = TimeOf(registered.NextRunTime);

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Windows task [{name}] starts [{program}] at [{timing}]", this, GPALObjectType.Other);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException || (ex is COMException denied && ACCESS_DENIED == denied.HResult))
                {
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows refused to register task [{name}]. A task that runs when the computer starts, or one set as administrator before, needs the program run as administrator", this, GPALObjectType.Other);
                }
                // what Task Scheduler and the late-bound calls to it can throw
                catch (Exception ex) when (ex is COMException || ex is ArgumentException || ex is InvalidCastException
                                        || ex is MissingMemberException || ex is TargetParameterCountException || ex is OverflowException
                                        || ex is NotSupportedException || ex is RuntimeBinderException || ex is IOException)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Windows task [{name}] could not be registered", this, GPALObjectType.Other, ex);
                }
                finally
                {
                    if (null != service)
                        Marshal.FinalReleaseComObject(service);
                }

            return this;
        }
        /// <summary>
        /// Takes the task out of Task Scheduler, by its name. When there is no task by that name nothing is done.
        /// </summary>
        /// <returns>Fluent interface to register the task again or read it</returns>
        public IAllowWindowsTaskActions Remove()
        {
            dynamic service = null;

            if (0 == name.Trim().Length)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "The Windows task has no name, WithName, so none was removed", this, GPALObjectType.Other);
            else
                try
                {
                    service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                    service.Connect();
                    service.GetFolder("\\").DeleteTask(name, 0);
                    nextRun = null;

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Windows task [{name}] was removed", this, GPALObjectType.Other);
                }
                catch (Exception ex) when (ex is FileNotFoundException || (ex is COMException missing && FILE_NOT_FOUND == missing.HResult))
                {
                    // no task by that name
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException || (ex is COMException denied && ACCESS_DENIED == denied.HResult))
                {
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows refused to remove task [{name}]. A task set as administrator needs the program run as administrator", this, GPALObjectType.Other);
                }
                catch (Exception ex) when (ex is COMException || ex is ArgumentException || ex is InvalidCastException
                                        || ex is MissingMemberException || ex is TargetParameterCountException || ex is RuntimeBinderException)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Windows task [{name}] could not be removed", this, GPALObjectType.Other, ex);
                }
                finally
                {
                    if (null != service)
                        Marshal.FinalReleaseComObject(service);
                }

            return this;
        }
        /// <summary>
        /// Gives the tasks in Task Scheduler whose names start with this task's name, capitals aside, each with its
        /// name, program, command line, description and next run. A task given can be removed with its Remove. A task
        /// Windows will not show is left out.
        /// </summary>
        /// <param name="tasks">The tasks found, by name</param>
        /// <returns>Fluent interface to register or remove this task</returns>
        public IAllowWindowsTaskActions GetTasks(out List<IGPALWindowsTask> tasks)
        {
            List<IGPALWindowsTask> found = new List<IGPALWindowsTask>();
            dynamic service = null;

            try
            {
                service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                service.Connect();

                foreach (dynamic task in service.GetFolder("\\").GetTasks(0))
                    if (true == ((string)task.Name).StartsWith(name, StringComparison.OrdinalIgnoreCase))
                    {
                        GPALWindowsTask read = Read(task);

                        if (null != read)
                            found.Add(read);
                    }

                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Found [{found.Count}] Windows tasks whose names start with [{name}]", this, GPALObjectType.Other);
            }
            catch (Exception ex) when (ex is COMException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidCastException
                                    || ex is MissingMemberException || ex is TargetParameterCountException || ex is RuntimeBinderException)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"The Windows tasks whose names start with [{name}] could not be read", this, GPALObjectType.Other, ex);
            }
            finally
            {
                if (null != service)
                    Marshal.FinalReleaseComObject(service);
            }

            tasks = found.OrderBy(task => task.Name, StringComparer.OrdinalIgnoreCase).ToList();

            return this;
        }

        /// <summary>
        /// One task of Task Scheduler as a GPAL task, or null when Windows will not show what it is set to.
        /// </summary>
        /// <param name="task">Task Scheduler's task</param>
        /// <returns>The task, or null</returns>
        private static GPALWindowsTask Read(dynamic task)
        {
            GPALWindowsTask read = null;

            try
            {
                dynamic definition = task.Definition;
                GPALWindowsTask made = new GPALWindowsTask
                {
                    name = (string)task.Name,
                    description = (string)definition.RegistrationInfo.Description ?? string.Empty,
                    nextRun = TimeOf(task.NextRunTime),
                };

                // the first thing the task starts is what it is shown by
                foreach (dynamic action in definition.Actions)
                    if (TASK_ACTION_EXEC == (int)action.Type && 0 == made.program.Length)
                    {
                        made.program = (string)action.Path ?? string.Empty;
                        made.arguments = (string)action.Arguments ?? string.Empty;
                    }

                read = made;
            }
            catch (Exception ex) when (ex is COMException || ex is UnauthorizedAccessException || ex is InvalidCastException
                                    || ex is MissingMemberException || ex is RuntimeBinderException)
            {
                // a task Windows will not show
            }

            return read;
        }

        /// <summary>
        /// A time Task Scheduler gave, or null for the empty time it gives when a task has none.
        /// </summary>
        /// <param name="time">Task Scheduler's time</param>
        /// <returns>The time, or null</returns>
        private static DateTime? TimeOf(object time)
        {
            return time is DateTime given && 1990 < given.Year ? given : (DateTime?)null;
        }
    }
}
