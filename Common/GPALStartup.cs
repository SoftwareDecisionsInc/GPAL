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
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.CSharp.RuntimeBinder;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// Has Windows start the program by itself, at logon or when the computer starts, through a Task Scheduler task
    /// named "GPAL", the program's name and the user's. The task starts the program with an argument that says why, which
    /// StartedAt reads. Nothing is written to the user's profile.
    /// </summary>
    internal static class GPALStartup
    {
        /// <summary>The argument the task starts the program with at logon</summary>
        internal const string LOGON_ARGUMENT = "--gpal-logon";
        /// <summary>The argument the task starts the program with when the computer starts</summary>
        internal const string WINDOWS_START_ARGUMENT = "--gpal-windows-start";

        // Task Scheduler's numbers for what is set below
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

        /// <summary>How long after logon or start the program waits, so the network and the desktop are up</summary>
        private const string DELAY = "PT30S";

        /// <summary>
        /// Why this run of the program started: RunAt.Logon or RunAt.WindowsStart when the task started it, and
        /// RunAt.Never when it was started any other way.
        /// </summary>
        internal static RunAt StartedAt { get; } = ReadStartedAt();

        private static RunAt ReadStartedAt()
        {
            string[] arguments = Environment.GetCommandLineArgs();

            return true == Array.Exists(arguments, argument => LOGON_ARGUMENT == argument) ? RunAt.Logon
                 : true == Array.Exists(arguments, argument => WINDOWS_START_ARGUMENT == argument) ? RunAt.WindowsStart
                 : RunAt.Never;
        }

        /// <summary>
        /// Makes the task match what is asked: made or changed for Logon and WindowsStart, removed for Never. A task
        /// that already matches is left alone, so a program can ask on every run.
        /// </summary>
        /// <param name="runAt">When Windows is to start the program</param>
        /// <param name="source">The object asking, for the events</param>
        internal static void Register(RunAt runAt, object source)
        {
            string program = System.Windows.Forms.Application.ExecutablePath;
            string user = WindowsIdentity.GetCurrent().Name;
            // one task per program and user, so two people on one computer each get their own
            string name = $"GPAL {Path.GetFileNameWithoutExtension(program)} {user.Substring(user.LastIndexOf('\\') + 1)}";
            bool atLogon = RunAt.Logon == runAt;
            string argument = true == atLogon ? LOGON_ARGUMENT : WINDOWS_START_ARGUMENT;
            dynamic service = null;

            try
            {
                service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                service.Connect();

                dynamic folder = service.GetFolder("\\");
                string existing = TaskXml(folder, name, out bool unreadable);

                if (true == unreadable && RunAt.WindowsStart == runAt)
                    // a WindowsStart task is set as administrator and may be readable only that way; a later run
                    // asking for it again leaves it as it is
                    GPAL.PublishSimpleEvent(GPALEventType.DEBUG, $"Task [{name}] was set as administrator and is left as it is", source, GPALObjectType.GPALForm);
                else if (true == unreadable)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Task [{name}] was set as administrator, so changing it to [{runAt}] needs the program run as administrator", source, GPALObjectType.GPALForm);
                else if (RunAt.Never == runAt)
                {
                    if (null != existing)
                    {
                        folder.DeleteTask(name, 0);
                        GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Windows no longer starts [{program}]; task [{name}] was removed", source, GPALObjectType.GPALForm);
                    }
                }
                else if (null == existing
                      || false == existing.Contains(true == atLogon ? "<LogonTrigger>" : "<BootTrigger>")
                      || false == existing.Contains(true == atLogon ? "<LogonType>InteractiveToken</LogonType>" : "<LogonType>S4U</LogonType>")
                      || false == existing.Contains($"<Command>{XmlText(program)}</Command>")
                      || false == existing.Contains($"<Arguments>{argument}</Arguments>"))
                {
                    dynamic definition = service.NewTask(0);

                    definition.RegistrationInfo.Description = $"Starts {program} {(true == atLogon ? "when " + user + " logs on" : "when the computer starts")}. Set by the program's WithRunAt.";
                    definition.Settings.DisallowStartIfOnBatteries = false;
                    definition.Settings.StopIfGoingOnBatteries = false;
                    // the default stops a task after three days; a watcher runs until it is closed
                    definition.Settings.ExecutionTimeLimit = "PT0S";
                    definition.Settings.MultipleInstances = TASK_INSTANCES_IGNORE_NEW;
                    // the default, 7, starts the program and the browsers it opens below normal
                    definition.Settings.Priority = TASK_PRIORITY_NORMAL;

                    dynamic trigger = definition.Triggers.Create(true == atLogon ? TASK_TRIGGER_LOGON : TASK_TRIGGER_BOOT);
                    trigger.Delay = DELAY;
                    if (true == atLogon)
                        trigger.UserId = user;

                    definition.Principal.UserId = user;
                    // at logon it runs on the user's desktop; at start it runs as the user with no desktop and no password stored
                    definition.Principal.LogonType = true == atLogon ? TASK_LOGON_INTERACTIVE_TOKEN : TASK_LOGON_S4U;
                    definition.Principal.RunLevel = TASK_RUNLEVEL_LUA;

                    dynamic action = definition.Actions.Create(TASK_ACTION_EXEC);
                    action.Path = program;
                    action.Arguments = argument;
                    action.WorkingDirectory = Path.GetDirectoryName(program);

                    folder.RegisterTaskDefinition(name, definition, TASK_CREATE_OR_UPDATE, user, null, true == atLogon ? TASK_LOGON_INTERACTIVE_TOKEN : TASK_LOGON_S4U);

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Windows starts [{program}] at [{runAt}]; task [{name}] in Task Scheduler", source, GPALObjectType.GPALForm);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || (ex is COMException denied && ACCESS_DENIED == denied.HResult))
            {
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Windows refused to set task [{name}] to [{runAt}]. Starting at WindowsStart, or changing a task set as administrator, needs the program run as administrator once", source, GPALObjectType.GPALForm);
            }
            // what Task Scheduler and the late-bound calls to it can throw
            catch (Exception ex) when (ex is COMException || ex is ArgumentException || ex is InvalidCastException
                                    || ex is MissingMemberException || ex is TargetParameterCountException || ex is OverflowException
                                    || ex is NotSupportedException || ex is RuntimeBinderException)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Task [{name}] could not be set to [{runAt}]", source, GPALObjectType.GPALForm, ex);
            }
            finally
            {
                if (null != service)
                    Marshal.FinalReleaseComObject(service);
            }
        }

        /// <summary>
        /// Text as Task Scheduler writes it in a task's XML, which escapes only &amp;, &lt; and &gt;.
        /// </summary>
        /// <param name="text">The text</param>
        /// <returns>The text escaped</returns>
        private static string XmlText(string text)
        {
            return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        /// <summary>
        /// The task's definition as XML, or null when there is no task by that name or it cannot be read.
        /// </summary>
        /// <param name="folder">Task Scheduler's root folder</param>
        /// <param name="name">The task's name</param>
        /// <param name="unreadable">True when the task is there but Windows refused to show it</param>
        /// <returns>The XML, or null</returns>
        private static string TaskXml(dynamic folder, string name, out bool unreadable)
        {
            string xml = null;

            unreadable = false;

            try
            {
                xml = (string)folder.GetTask(name).Xml;
            }
            catch (Exception ex) when (ex is FileNotFoundException || (ex is COMException missing && FILE_NOT_FOUND == missing.HResult))
            {
                // no task by that name
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || (ex is COMException denied && ACCESS_DENIED == denied.HResult))
            {
                unreadable = true;
            }

            return xml;
        }
    }
}
