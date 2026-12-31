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
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// What runs workflow text. The GPAL.Runner package hands GPAL one through
    /// <see cref="GPAL.RegisterRunnerEngine"/>; GPAL itself has none, so it carries no compiler.
    /// </summary>
    public interface IRunnerEngine
    {
        /// <summary>Starts a session: one thread and one set of variables, kept from run to run.</summary>
        /// <returns>The session</returns>
        IRunnerSession StartSession();
    }

    /// <summary>
    /// One runner session. Every workflow it is given runs on the session's own thread, and a variable one workflow
    /// declares is there for the next.
    /// </summary>
    public interface IRunnerSession
    {
        /// <summary>
        /// Runs the workflow's text and waits for it. The values in its Variables go in as variables, every variable
        /// the session holds is put back in Variables, and Succeeded, Duration, Failure and CompileErrors say how it went.
        /// </summary>
        /// <param name="workflow">The workflow to run</param>
        /// <returns>False when the session ended before it ran the workflow</returns>
        bool Run(GPALRunnerWorkflow workflow);

        /// <summary>Ends the session and its thread.</summary>
        void Close();

        /// <summary>True once the session's thread has ended, by Close or by workflow text that ended it.</summary>
        bool Ended { get; }
    }

    /// <summary>
    /// The text of a workflow for GPAL.Runner, the values that go into it and the values that come out of it.
    /// </summary>
    /// <example>
    /// <code>
    /// GPALRunnerWorkflow scrape = GPAL.RunnerWorkflow
    ///     .WithText(@"
    ///         IGPALGrid&lt;string&gt; people = GPAL.Grid.ToGPALObject();
    ///         GPAL.Browser
    ///             .GoTo(url)
    ///             .WithSelector((Selector)""td.name"")
    ///             .GetGrid(ref people)
    ///             .Close();")
    ///     .WithVariables(new Dictionary&lt;string, object&gt; { ["url"] = "https://example.com/people" })
    ///     .ToGPALObject();
    ///
    /// GPAL.Runner
    ///     .Run(scrape)
    ///     .Close();
    ///
    /// IGPALGrid&lt;string&gt; people = (IGPALGrid&lt;string&gt;)scrape.Variables["people"];
    /// </code>
    /// </example>
    public class GPALRunnerWorkflow : IAllowRunnerWorkflowSettings
    {
        /// <summary>The workflow text: C# statements, as they would be written inside a method.</summary>
        public string Text { get; private set; } = "";

        /// <summary>
        /// The values handed to the text as variables, by name. After a run it also holds every variable the session
        /// has, so what the text read with out or ref is here under the variable's name.
        /// </summary>
        public Dictionary<string, object> Variables { get; private set; } = new Dictionary<string, object>();

        /// <summary>True when the last run compiled and ran to the end without throwing.</summary>
        public bool Succeeded { get; set; }

        /// <summary>How long the last run took, whether it finished or not.</summary>
        public TimeSpan Duration { get; set; }

        /// <summary>What the last run threw, or the compiler's refusal, or null when it succeeded.</summary>
        public Exception Failure { get; set; }

        /// <summary>The compiler's errors for the last run, one per entry, each with its line and column in the text.</summary>
        public List<string> CompileErrors { get; private set; } = new List<string>();

        internal GPALRunnerWorkflow()
        {
        }

        /// <summary>
        /// The workflow text: C# statements, as they would be written inside a method. It may start with its own
        /// using lines, and may declare methods and classes.
        /// </summary>
        /// <param name="text">The workflow text</param>
        /// <returns>Fluent interface to set more or end the declaration</returns>
        public IAllowRunnerWorkflowSettings WithText(string text)
        {
            Text = text ?? "";

            return this;
        }

        /// <summary>The workflow text, read from a file.</summary>
        /// <param name="file">The file that holds the workflow text</param>
        /// <returns>Fluent interface to set more or end the declaration</returns>
        public IAllowRunnerWorkflowSettings WithFile(GPALFile file)
        {
            string path = file?.Filename;

            if (true == string.IsNullOrEmpty(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said which file holds the workflow text", this, GPALObjectType.Other);
            else if (false == File.Exists(path))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"There is no workflow text file at [{path}]", this, GPALObjectType.Other);
            else
                Text = File.ReadAllText(path);

            return this;
        }

        /// <summary>
        /// The values the text can use as variables, by name. The runner writes its variables back into this same
        /// dictionary after each run.
        /// </summary>
        /// <param name="variables">Name and value of each variable to hand in</param>
        /// <returns>Fluent interface to set more or end the declaration</returns>
        public IAllowRunnerWorkflowSettings WithVariables(Dictionary<string, object> variables)
        {
            if (null == variables)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, "There are no variables to hand in, so the workflow keeps the ones it has", this, GPALObjectType.Other);
            else
                Variables = variables;

            return this;
        }

        /// <summary>Ends the declaration.</summary>
        /// <returns>The workflow, ready for GPAL.Runner</returns>
        public GPALRunnerWorkflow ToGPALObject()
        {
            return this;
        }
    }

    /// <summary>
    /// Runs workflow text while the program is running. One runner is one session: its workflows run one after
    /// another on a thread of the session's own, and a variable one declares is there for the next. Needs the
    /// GPAL.Runner package, registered once at startup with GPALRunner.Register().
    /// </summary>
    public class GPALWorkflowRunner : IRunner
    {
        private IRunnerSession session = null;
        private readonly object sessionGate = new object();

        internal GPALWorkflowRunner()
        {
        }

        /// <summary>
        /// Runs one workflow in this session and waits for it. What it declared stays for the next run, and is put
        /// in the workflow's Variables.
        /// </summary>
        /// <param name="workflow">The workflow to run</param>
        /// <returns>Fluent interface to run more or close the session</returns>
        public IAllowRunnerActions Run(GPALRunnerWorkflow workflow)
        {
            if (null == workflow)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "There is no workflow to run", this, GPALObjectType.Other);
            else if (null == GPAL.RunnerEngine)
            {
                workflow.Succeeded = false;
                workflow.Failure = null;
                workflow.Duration = TimeSpan.Zero;
                workflow.CompileErrors.Clear();
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Running workflow text needs the GPAL.Runner package, added and registered with GPALRunner.Register() at startup, so nothing was run", this, GPALObjectType.Other);
            }
            else
            {
                IRunnerSession current;

                // a session whose thread the workflow text ended is replaced by a new one
                lock (sessionGate)
                {
                    if (null == session || true == session.Ended)
                        session = GPAL.RunnerEngine.StartSession();

                    current = session;
                }

                // a session that ended before it ran the workflow is replaced, and the workflow runs in the new one
                if (false == current.Run(workflow))
                {
                    lock (sessionGate)
                    {
                        if (current == session || null == session || true == session.Ended)
                            session = GPAL.RunnerEngine.StartSession();

                        current = session;
                    }

                    if (false == current.Run(workflow))
                    {
                        workflow.Succeeded = false;
                        workflow.Failure = null;
                        workflow.Duration = TimeSpan.Zero;
                        workflow.CompileErrors.Clear();
                        GPAL.PublishSimpleEvent(GPALEventType.ERROR, "The runner's session ended before it ran the workflow, so the workflow was not run", this, GPALObjectType.Other);
                    }
                }

                foreach (string error in workflow.CompileErrors)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"The workflow text does not compile: [{error}]", this, GPALObjectType.Other);

                if (null != workflow.Failure && 0 == workflow.CompileErrors.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, "The workflow threw while it was running", this, GPALObjectType.Other, workflow.Failure);

                if (true == workflow.Succeeded)
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Ran the workflow text in [{workflow.Duration.TotalMilliseconds:0}] ms", this, GPALObjectType.Other);
            }

            return this;
        }

        /// <summary>
        /// Runs the workflows in order in this session and waits for them all. Each sees the variables the ones
        /// before it declared. One that fails is reported and the next still runs.
        /// </summary>
        /// <param name="workflows">The workflows to run, in order</param>
        /// <returns>Fluent interface to run more or close the session</returns>
        public IAllowRunnerActions Run(IEnumerable<GPALRunnerWorkflow> workflows)
        {
            if (null == workflows)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "There are no workflows to run", this, GPALObjectType.Other);
            else
                foreach (GPALRunnerWorkflow workflow in workflows)
                    Run(workflow);

            return this;
        }

        /// <summary>Ends the session and its thread. Anything the workflows opened is theirs to close first.</summary>
        public void Close()
        {
            IRunnerSession ending;

            lock (sessionGate)
            {
                ending = session;
                session = null;
            }

            if (null != ending)
                ending.Close();
        }

        /// <summary>Ends the declaration.</summary>
        /// <returns>The runner, to run workflows in one session</returns>
        public IRunner ToGPALObject()
        {
            return this;
        }
    }
}
