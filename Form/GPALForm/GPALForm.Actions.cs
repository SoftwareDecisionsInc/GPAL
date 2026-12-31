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
using System.Runtime.InteropServices;
using static GenerallyPositive.Enums;

namespace GenerallyPositive.GPALForm
{
    public partial class GPALForm
    {
        /// <summary>
        /// Fill in (overwrite) the forms inputs using tokens derived from the database.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputDatabase">GPAL Database object</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions FillInFrom(GPALDatabase inputDatabase)
        {
            FormSettings.myForm.InputDatabase = inputDatabase;
            DatabaseHelper.TokenizeDatabase(inputDatabase);
            FormHelper.FillInWithTokens(this, new List<IGPALGrid<string>> { inputDatabase.Tokens }, WriteMode.Overwrite);
            return this;
        }
        /// <summary>
        /// Append to the end of the forms inputs using tokens derived from the database.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputDatabase">GPAL Database object</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions AppendFrom(GPALDatabase inputDatabase)
        {
            FormSettings.myForm.InputDatabase = inputDatabase;
            DatabaseHelper.TokenizeDatabase(inputDatabase);
            FormHelper.FillInWithTokens(this, new List<IGPALGrid<string>> { inputDatabase.Tokens }, WriteMode.Append);
            return this;
        }
        /// <summary>
        /// Insert at the beginning of the forms inputs using tokens derived from the database.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputDatabase">GPAL Database object</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions InsertFrom(GPALDatabase inputDatabase)
        {
            FormSettings.myForm.InputDatabase = inputDatabase;
            DatabaseHelper.TokenizeDatabase(inputDatabase);
            FormHelper.FillInWithTokens(this, new List<IGPALGrid<string>> { inputDatabase.Tokens }, WriteMode.Insert);
            return this;
        }
        /// <summary>
        /// Fill in (overwrite) the forms inputs using tokens derived from the file.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputFile">GPAL File object</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions FillInFrom(GPALFile inputFile)
        {
            FormSettings.myForm.InputFile = inputFile;
            if (false == FileHelper.TokenizeFile(inputFile))
            {
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Unable to tokenize file [{inputFile.Filename}]. Continuing.", inputFile, GPALObjectType.GPALFile);
                return this;
            }
            FormHelper.FillInWithTokens(this, ((IGPALFileInternal)inputFile).TokenList, WriteMode.Overwrite);
            return this;
        }
        /// <summary>
        /// Append to the end of the forms inputs using tokens derived from the file.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputFile">GPAL File object</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions AppendFrom(GPALFile inputFile)
        {
            FormSettings.myForm.InputFile = inputFile;
            if (false == FileHelper.TokenizeFile(inputFile))
            {
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Unable to tokenize file [{inputFile.Filename}]. Continuing.", inputFile, GPALObjectType.GPALFile);
                return this;
            }
            FormHelper.FillInWithTokens(this, ((IGPALFileInternal)inputFile).TokenList, WriteMode.Append);
            return this;
        }
        /// <summary>
        /// Insert at the beginning of the forms inputs using tokens derived from the file.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputFile">GPAL File object</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions InsertFrom(GPALFile inputFile)
        {
            FormSettings.myForm.InputFile = inputFile;
            if (false == FileHelper.TokenizeFile(inputFile))
            {
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Unable to tokenize file [{inputFile.Filename}]. Continuing.", inputFile, GPALObjectType.GPALFile);
                return this;
            }
            FormHelper.FillInWithTokens(this, ((IGPALFileInternal)inputFile).TokenList, WriteMode.Insert);
            return this;
        }
        /// <summary>
        /// Fill in (overwrite) the forms inputs using tokens derived from the GPALGrid.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputGrid">Input tokens rows/column in nested lists</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions FillInFrom(IGPALGrid<string> inputGrid)
        {
            FormHelper.FillInWithTokens(this, new List<IGPALGrid<string>> { inputGrid }, WriteMode.Overwrite);
            return this;
        }
        /// <summary>
        /// Append to the end of the forms inputs using tokens derived from the GPALGrid.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputGrid">Input tokens rows/column in nested lists</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions AppendFrom(IGPALGrid<string> inputGrid)
        {
            FormHelper.FillInWithTokens(this, new List<IGPALGrid<string>> { inputGrid }, WriteMode.Append);
            return this;
        }
        /// <summary>
        /// Insert at the beginning of the forms inputs using tokens derived from the GPALGrid.<br/>
        /// Used after .Show()<br/>
        /// Use with CallAfterFillIn to automate your form
        /// </summary>
        /// <param name="inputGrid">Input tokens rows/column in nested lists</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions InsertFrom(IGPALGrid<string> inputGrid)
        {
            FormHelper.FillInWithTokens(this, new List<IGPALGrid<string>> { inputGrid }, WriteMode.Insert);
            return this;
        }
        // An exception from a button's workflow must not close the form. Publish it and keep the form open.
        private static bool workflowFailureHandled = false;

        private void KeepFormAliveOnWorkflowFailure()
        {
            if (true == workflowFailureHandled) return;

            workflowFailureHandled = true;

            // Only subscribe; the exception mode cannot be set once a control exists on the thread. WinForms sends
            // exceptions to an attached handler anyway.
            System.Windows.Forms.Application.ThreadException += (sender, args) =>
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"The form kept going after [{args.Exception?.GetType().Name}]", null, GPALObjectType.GPALForm, args.Exception);
        }

        /// <summary>
        /// Show the GPAL form as a modal. Use LAST in a form workflow.<br/>
        /// <b>NOTE:</b> This blocks workflows and FillIn methods, use Show() with FillIns
        /// </summary>
        /// <returns>Fluent interface allowing you to show or hide your GPAL form</returns>
        public IAllowFormActions ShowDialog()
        {
            KeepFormAliveOnWorkflowFailure();
            SizeForm();
            FormSettings.myForm.ResumeLayout();
            if (true == FormSettings.myForm.Visible)
                FormSettings.myForm.Hide();

            // started with no desktop, as RunAt.WindowsStart does, where Windows refuses a modal form: the form runs
            // unseen, its callbacks and timers working, until it is hidden or closed, or Application.Exit is called
            if (false == Environment.UserInteractive)
            {
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"There is no desktop, so form [{FormSettings.myForm.Text}] runs unseen", this, GPALObjectType.GPALForm);
                RunUnseen();
            }
            else
                FormSettings.myForm.ShowDialog();

            return this;
        }

        [DllImport("user32.dll")]
        private static extern bool WaitMessage();

        /// <summary>
        /// ShowDialog without its modal loop: the form shows, a close from code hides it rather than disposing it, and
        /// once it is hidden this returns, as ShowDialog does. Application.Exit closes it and returns too.
        /// </summary>
        private void RunUnseen()
        {
            GPALFormForm form = FormSettings.myForm;
            // added last, so a handler of the program's that cancels the close has already had its say
            System.Windows.Forms.FormClosingEventHandler hideInstead = (sender, e) =>
            {
                if (false == e.Cancel)
                {
                    // Application.Exit, a Windows shutdown and Task Manager close the form; anything else only hides it
                    if (System.Windows.Forms.CloseReason.ApplicationExitCall != e.CloseReason
                        && System.Windows.Forms.CloseReason.WindowsShutDown != e.CloseReason
                        && System.Windows.Forms.CloseReason.TaskManagerClosing != e.CloseReason)
                        e.Cancel = true;

                    // hidden either way, which ends the loop below, since a closing form that is not modal is not hidden on .NET 10
                    form.Hide();

                    // a form that is hidden rather than closed gets no FormClosed from Windows Forms, so its handlers run here
                    if (true == e.Cancel)
                        RaiseFormClosed(form, new System.Windows.Forms.FormClosedEventArgs(e.CloseReason));
                }
            };

            form.FormClosing += hideInstead;
            form.Show();

            // the messages the form, its controls and its timers need, until it is hidden or gone
            while (true == form.Visible && false == form.IsDisposed)
            {
                System.Windows.Forms.Application.DoEvents();

                if (true == form.Visible && false == form.IsDisposed)
                    WaitMessage();
            }

            form.FormClosing -= hideInstead;
        }
        /// <summary>
        /// Show the GPAL form so it may be automated by tokens. Use ShowDialog when the form workflow ends.<br/>
        /// </summary>
        /// <example>
        /// <code>
        /// GenerallyPositive.Form.Form myForm = (GenerallyPositive.Form.Form)GPAL.Form
        ///     .WithTitle("Simple Form Test")
        ///     .WithLeft(1500)
        ///     .WithTop(100)
        ///     .WithWidth(350)
        ///     .WithFormControl(gPALLabel)
        ///     .WithFormControl(gPalInput)
        ///     .WithFormControl(gPALTextArea)
        ///     .CallAfterFillIn(CallAFterFillIn)   // call after the form inputs are filled with tokens
        ///     .Show()
        ///     .FillInFrom(inputFile)  // fill in the two input using tokens (eg., "test, this")
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <returns>Fluent interface which allows you to automate entering tokens</returns>
        public IAllowFormActionsAndFillIn Show()
        {
            KeepFormAliveOnWorkflowFailure();
            SizeForm();
            FormSettings.myForm.ResumeLayout();
            if (true == FormSettings.myForm.Visible)
                FormSettings.myForm.Hide();
            FormSettings.myForm.Show();

            return this;
        }
        /// <summary>
        /// Hide the GPAL form. This will essentially terminate the program if .ShowDialog() is the last method in main and hide is called via a button click handler.
        /// </summary>
        /// <example>
        /// <code>
        /// static GPALButton gPalButton1 = (GPALButton)GPAL.Button
        ///     .WithName("button1")
        ///     .WithText("Exit")
        ///     .WithCallback&lt;EventHandler&gt;(ExitButtonClickHandler)
        ///     .WithShortcutKey(System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.E);  // Alt-E
        ///     
        /// static void Main(string[] args)
        /// {
        ///     Form myForm = (Form)GPAL.Form
        ///         .WithTitle("Simple Form Test")
        ///         .WithFormControl(gPalButton1)
        ///         .ShowDialog();
        /// }
        ///     
        /// private static void ExitButtonClickHandler(object sender, EventArgs e)
        /// {
        ///     Control control = (Control)sender;
        ///     
        ///     while (null != control.Parent)
        ///         control = control.Parent;
        ///     control.Hide();
        /// }
        /// </code>
        /// </example>
        /// <returns>Fluent interface which allows you to control your form.</returns>
        public IAllowFormActions Hide()
        {
            FormSettings.myForm.Hide();
            return this;
        }
        /// <summary>
        /// Brings a minimized form back up and puts it in front. A form sent to the tray with WithMinimizeToTray comes
        /// out of it, with its taskbar button, as a double-click on the tray icon brings it. A form that is up already
        /// is put in front. It can be called from any thread.
        /// </summary>
        /// <example>
        /// <code>
        /// static GPALBarItem openItem = (GPALBarItem)GPAL.BarItem
        ///     .WithText("Open")
        ///     .WithCallback&lt;EventHandler&gt;((s, e) =&gt; form.Restore())
        ///     .ToGPALObject();
        /// </code>
        /// </example>
        /// <returns>Fluent interface which allows you to control your form.</returns>
        public IAllowFormActions Restore()
        {
            GPALFormForm form = FormSettings.myForm;

            Action restore = () =>
            {
                if (System.Windows.Forms.FormWindowState.Minimized == form.WindowState)
                    form.WindowState = System.Windows.Forms.FormWindowState.Normal;

                form.Activate();
            };

            if (true == form.InvokeRequired)
                form.BeginInvoke(restore);
            else
                restore();

            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"The form [{FormSettings.myForm.Text}] was brought back up", this, GPALObjectType.GPALForm);

            return this;
        }
    }
}
