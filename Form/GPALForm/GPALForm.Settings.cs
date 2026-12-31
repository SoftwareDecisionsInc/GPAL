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
using System.Windows.Forms;
using static GenerallyPositive.Enums;

namespace GenerallyPositive.GPALForm
{
    public partial class GPALForm
    {
        /// <summary>
        /// Sets a handler for the form closing. A FormClosingEventHandler runs before the form closes, and keeps it
        /// open when it sets Cancel. A FormClosedEventHandler runs once the form has closed.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Form
        ///     .WithTitle("Form Closing Test")
        ///     .WithCallback&lt;FormClosingEventHandler&gt;(OnClosing)
        ///     .WithFormControl(gPALLabel)
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="handler">A FormClosingEventHandler or a FormClosedEventHandler</param>
        /// <returns>Fluent interface to name the event or create your GPAL GUI</returns>
        public IAllowForEventFormSettings WithCallback<TDelegate>(TDelegate handler)
            where TDelegate : Delegate
        {
            lastFormCallback = handler is FormClosingEventHandler || handler is FormClosedEventHandler ? handler : null;

            callbackRefused = null == lastFormCallback;

            if (null != lastFormCallback)
                formCallbacks.Add(lastFormCallback);
            else
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"A form takes a FormClosingEventHandler or a FormClosedEventHandler, so the [{handler?.GetType().Name}] handler was not added", this, GPALObjectType.GPALForm);

            return this;
        }

        /// <summary>
        /// Names the form event the handler given to WithCallback just before this is for.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Form
        ///     .WithTitle("Form Closed Test")
        ///     .WithCallback&lt;FormClosedEventHandler&gt;(OnClosed)
        ///     .ForEvent(ControlEventType.FormClosed)
        ///     .WithFormControl(gPALLabel)
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="eventType">FormClosing or FormClosed</param>
        /// <returns>Fluent interface to create your GPAL GUI</returns>
        public IAllowFormSettingsAndActions ForEvent(ControlEventType eventType)
        {
            bool fits = (ControlEventType.FormClosing == eventType && lastFormCallback is FormClosingEventHandler)
                     || (ControlEventType.FormClosed == eventType && lastFormCallback is FormClosedEventHandler);

            // a handler WithCallback refused has had its error there
            if (null == lastFormCallback && true == callbackRefused)
                callbackRefused = false;
            else if (null == lastFormCallback)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"ForEvent [{eventType}] has no handler before it. Add one with WithCallback first", this, GPALObjectType.GPALForm);
            else if (false == fits)
            {
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"A [{lastFormCallback.GetType().Name}] handler does not fit a form's [{eventType}] event, so it was taken off", this, GPALObjectType.GPALForm);
                formCallbacks.Remove(lastFormCallback);
            }

            lastFormCallback = null;

            return this;
        }

        /// <summary>
        /// The handlers given to WithCallback. Each runs on the event its type is for.
        /// </summary>
        private readonly List<Delegate> formCallbacks = new List<Delegate>();

        /// <summary>
        /// The handler the last WithCallback added, which a ForEvent straight after it names the event for.
        /// </summary>
        private Delegate lastFormCallback;
        // true when the WithCallback just before refused its handler
        private bool callbackRefused;

        /// <summary>
        /// Runs every FormClosingEventHandler given to WithCallback.
        /// </summary>
        /// <param name="sender">The form</param>
        /// <param name="e">Why the form is closing, and whether it stays open</param>
        private void RaiseFormClosing(object sender, FormClosingEventArgs e)
        {
            foreach (FormClosingEventHandler handler in formCallbacks.OfType<FormClosingEventHandler>().ToList())
                handler(sender, e);
        }

        /// <summary>
        /// Runs every FormClosedEventHandler given to WithCallback.
        /// </summary>
        /// <param name="sender">The form</param>
        /// <param name="e">Why the form closed</param>
        private void RaiseFormClosed(object sender, FormClosedEventArgs e)
        {
            foreach (FormClosedEventHandler handler in formCallbacks.OfType<FormClosedEventHandler>().ToList())
                handler(sender, e);
        }

        /// <summary>
        /// Define the initial width of your GPAL form
        /// </summary>
        /// <param name="width">Width in pixels</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithWidth(int width)
        {
            FormSettings.width = width;
            FormSettings.myForm.Width = width;
            // ensure the right edge is on-screen, but the left edge could be off-screen if the form is too wide
            if (FormSettings.left > (Screen.PrimaryScreen.Bounds.Width - width))
                FormSettings.left = Screen.PrimaryScreen.Bounds.Width - width - 2;

            FormSettings.myForm.InitialSize = new Size(FormSettings.myForm.Width, FormSettings.myForm.Height);

            return this;
        }
        /// <summary>
        /// Sets the width of every button on the form, in pixels.<br/>
        /// A button with its own .WithWidth keeps it. 0 restores full width. Existing buttons are resized too, so order
        /// relative to .WithFormControl does not matter, and it can change while the form is open.
        /// </summary>
        /// <param name="width">Width in pixels</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithButtonWidth(int width)
        {
            FormSettings.buttonWidth = width;

            foreach (GPALControl gPALControl in FormSettings.myForm.ControlList)
                if (gPALControl is GPALButton gPALButton
                    && 0 >= gPALButton.Width
                    && gPALButton.WindowsControl is Control windowsControl)
                {
                    if (0 < width)
                        ApplyWidth(width, windowsControl);
                    else
                        // No width restores full width by re-anchoring left and right.
                        GPALControl.OnUi(windowsControl, () =>
                            windowsControl.Anchor = windowsControl.Anchor | AnchorStyles.Left | AnchorStyles.Right);
                }

            return this;
        }
        /// <summary>
        /// Define the initial height of your GPAL form. Without it the form takes the height its content needs.
        /// </summary>
        /// <param name="height">Height in pixels</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithHeight(int height)
        {
            FormSettings.height = height;
            FormSettings.myForm.Height = height;
            // ensure the bottom is on-screen, but this could put the grab bar off-screen
            if (FormSettings.top > (Screen.PrimaryScreen.Bounds.Height - height))
                FormSettings.top = Screen.PrimaryScreen.Bounds.Height - height - 2;
            else
                FormSettings.top = (Screen.PrimaryScreen.Bounds.Height - height) / 2;  // center unless overridden by subsequent Top

            FormSettings.myForm.InitialSize = new Size(FormSettings.myForm.Width, FormSettings.myForm.Height);

            return this;
        }
        /// <summary>
        /// Define the initial coordinate of the top side of your GPAL form
        /// </summary>
        /// <param name="top"></param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithTop(int top)
        {
            FormSettings.top = top;
            FormSettings.myForm.Top = top;
            return this;
        }
        /// <summary>
        /// Define the initial coordinate of the left side of your GPAL form
        /// </summary>
        /// <param name="left"></param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithLeft(int left)
        {
            FormSettings.left = left;
            FormSettings.myForm.Left = left;
            return this;
        }
        /// <summary>
        /// Add a handler to call after a row of tokens is consumed and after all inputs are filled in with data.<br/>
        /// Only one CallAfterFillIn handler exists.<br/>
        /// Use FillInFrom[Database|File|GPALGrid] to loop thru data in your main workflow and then perform next workflow steps in the CallAfter handler.
        /// </summary>
        /// <param name="callAfterFillIn">Your callback</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions CallAfterFillIn(GPALForm.CallAfterFillInDelegate callAfterFillIn)
        {
            FormSettings.myForm.CallAfterFillIn = callAfterFillIn;
            return this;
        }
        /// <summary>
        /// Add a form control (GPALButton, GPALChart, etc.) to a GPALForm.<br/>
        /// Controls are displayed on one line in the order added.
        /// </summary>
        /// <example>
        /// <code>
        /// Form myForm = (Form)GPAL.Form
        ///     .WithTitle("Simple Form Test")
        ///     .WithFormControl(gPalButton1)
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="gPALControl"></param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithFormControl(GPALControl gPALControl)
        {
            return gPALControl switch
            {
                GPALButton btn => AddButton(btn),
                GPALChart ch => AddChart(ch),
                GPALComboBox cb => AddComboBox(cb),
                GPALDataGridView dgv => AddDataGridView(dgv),
                GPALDateTimePicker dtp => AddDateTimePicker(dtp),
                GPALCheckbox chk => AddCheckbox(chk),
                GPALFileSelector fs => AddFileSelector(fs),
                GPALInput inp => AddInput(inp),
                GPALLabel lbl => AddLabel(lbl),
                GPALLinkLabel lnk => AddLinkLabel(lnk),
                GPALSpacer space => AddSpacer(space),
                GPALListView lv => AddListView(lv),
                GPALMenuBar mb => AddMenuBar(mb),
                GPALNumericUpDown nud => AddNumericUpDown(nud),
                GPALPicture pic => AddPicture(pic),
                GPALProgressBar pb => AddProgressBar(pb),
                GPALSlider sl => AddSlider(sl),
                GPALRadioButton rb => AddRadioButton(rb),
                GPALRichTextBox rtb => AddRichTextBox(rtb),
                GPALStatusStrip ss => AddStatusStrip(ss),
                GPALToolbar tb => AddToolbar(tb),
                GPALTab tab => AddTab(tab),
                GPALSplitter sp => AddSplitter(sp),
                GPALGroupBox gb => AddGroupBox(gb),
                GPALTableLayoutPanel tlp => AddTableLayoutPanel(tlp),
                GPALTextArea ta => AddTextArea(ta),
                GPALTreeView tv => AddTreeView(tv),

                _ => this
            };
        }
        /// <summary>
        /// The title to display at the top of your form.
        /// </summary>
        /// <param name="title">Title to display</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithTitle(string title)
        {
            FormSettings.myForm.FormTitle = title;
            FormSettings.myForm.Text = title;
            return this;
        }
        /// <summary>
        /// The icon shown in the form's title bar and on the taskbar.<br/>
        /// An .ico is used as it is; any other picture (.png, .jpg, .bmp) is made into one.<br/>
        /// Without it the form shows the program's own icon when its project sets ApplicationIcon, and the GPAL
        /// robot head otherwise.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Form
        ///     .WithTitle("Order Entry")
        ///     .WithIcon(@"C:\icons\orders.ico")
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="iconFile">The .ico, or a picture to make one from</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithIcon(GPALFile iconFile)
        {
            string path = iconFile?.Filename;

            if (false == System.IO.File.Exists(path))
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Icon [{path}] was not found, the form keeps the icon it has", this, GPALObjectType.GPALForm);
            else if (true == path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                FormSettings.myForm.Icon = new Icon(path);
            else
                using (Bitmap picture = new Bitmap(path))
                    FormSettings.myForm.Icon = Icon.FromHandle(picture.GetHicon());

            return this;
        }
        /// <summary>
        /// Minimizing the form puts it in the tray: its taskbar button goes, the tray icon shows, and a double-click on
        /// the icon brings the form back. The form stays minimized rather than hidden, since a form shown with
        /// ShowDialog returns from it when hidden.
        /// </summary>
        /// <example>
        /// <code>
        /// static IGPALTray tray = GPAL.Tray
        ///     .WithText("FilingWatcher")
        ///     .ToGPALObject();
        ///
        /// GPAL.Form
        ///     .WithTitle("FilingWatcher")
        ///     .WithMinimizeToTray(tray)
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="tray">The tray icon the form goes to</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithMinimizeToTray(IGPALTray tray)
        {
            GPALTray gpalTray = tray as GPALTray;
            GPALFormForm form = FormSettings.myForm;

            if (null == gpalTray)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "WithMinimizeToTray was given no tray, so the form minimizes to the taskbar", this, GPALObjectType.GPALForm);
            else
            {
                bool inTray = false;

                FormSettings.HasTray = true;

                // however the form comes back, the icon's double-click, Alt+Tab or code, its taskbar button comes back
                form.Resize += (sender, e) =>
                {
                    if (FormWindowState.Minimized == form.WindowState && false == inTray)
                    {
                        inTray = true;
                        GPALTray.SetTaskbarButton(form.Handle, false);
                        gpalTray.Show();
                    }
                    else if (FormWindowState.Minimized != form.WindowState && true == inTray)
                    {
                        inTray = false;
                        GPALTray.SetTaskbarButton(form.Handle, true);
                    }
                };
                Action restore = () =>
                {
                    if (FormWindowState.Minimized == form.WindowState)
                        form.WindowState = FormWindowState.Normal;
                    form.Activate();
                };

                // the icon is made on the form's thread once the form is up; one made before then has its own thread
                gpalTray.ForForm(form, (sender, e) =>
                {
                    if (true == form.InvokeRequired)
                        form.BeginInvoke(restore);
                    else
                        restore();
                });

                // started by Windows at logon, or set to with WithStartInTray: the form opens minimized, which sends it
                // to the tray
                form.Load += (sender, e) =>
                {
                    if (RunAt.Logon == GPALStartup.StartedAt || true == FormSettings.StartInTray)
                        form.WindowState = FormWindowState.Minimized;
                };
                // the taskbar adds the button once the window first shows, which can come after the minimize took it away
                form.Shown += (sender, e) => form.BeginInvoke((Action)(() =>
                {
                    if (true == inTray)
                        GPALTray.SetTaskbarButton(form.Handle, false);
                }));
            }

            return this;
        }
        /// <summary>
        /// Opens the form in the tray, not on screen: the tray icon shows, there is no taskbar button, and a
        /// double-click on the icon brings the form up. For a form that has <see cref="WithMinimizeToTray(IGPALTray)"/>,
        /// set before it or after it. Without a tray the form opens on screen and a WARNING says so.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Form
        ///     .WithTitle("FilingWatcher")
        ///     .WithMinimizeToTray(tray)
        ///     .WithStartInTray(true)
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="enable"><c>true</c> to open the form in the tray; <c>false</c> to open it on screen.</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithStartInTray(bool enable = true)
        {
            GPALFormForm form = FormSettings.myForm;

            // the form says so once, as it loads, when it was set to open in the tray and has none
            if (false == FormSettings.StartInTrayChecked)
                form.Load += (sender, e) =>
                {
                    if (true == FormSettings.StartInTray && false == FormSettings.HasTray)
                        GPAL.PublishSimpleEvent(GPALEventType.WARNING, "WithStartInTray needs WithMinimizeToTray to give the form a tray, so the form opens on screen", this, GPALObjectType.GPALForm);
                };

            FormSettings.StartInTrayChecked = true;
            FormSettings.StartInTray = enable;

            return this;
        }
        /// <summary>
        /// Has Windows start the program by itself, through a Task Scheduler task named "GPAL", the program's name and the user's.
        /// A task that already matches is left alone, so this can sit in the form's chain and run every time.
        /// <list type="bullet">
        /// <item>RunAt.Logon: when you log on, 30 seconds later. A form with WithMinimizeToTray opens in the tray.</item>
        /// <item>RunAt.WindowsStart: when the computer starts, 30 seconds later, before anyone logs on. There is no
        /// desktop, so the form runs unseen and nothing shows on screen; send alerts with GPAL.Mail or GPAL.Notify.
        /// Setting it needs the program run as administrator once.</item>
        /// <item>RunAt.Never: removes the task, and the one WithRunAt(DateTime) set.</item>
        /// </list>
        /// GPAL.StartedAt says which started this run. The task starts the program with an argument, --gpal-logon or
        /// --gpal-windows-start, which a program reading its own arguments should pass over. To start the program once at
        /// a date and time, use WithRunAt(DateTime).
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Form
        ///     .WithTitle("FilingWatcher")
        ///     .WithMinimizeToTray(tray)
        ///     .WithRunAt(RunAt.Logon)
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="runAt">When Windows starts the program</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithRunAt(RunAt runAt)
        {
            GPALStartup.Register(runAt, this);

            return this;
        }
        /// <summary>
        /// Has Windows start the program once, at the date and time given, through a Task Scheduler task named "GPAL", the
        /// program's name and the user's, then "Scheduled". It runs on the user's desktop while the user is logged on, and
        /// a start missed because the computer was off or asleep runs as soon as Windows can after. Setting it again moves
        /// it to the new time, so a program can set its next run each time it runs; one already set for that time is left
        /// alone, so a whole time such as 8 in the morning is best; a time already past sets nothing and warns. A time given
        /// in UTC is taken to this computer's time. It is separate from the task WithRunAt(RunAt) sets, so a program can
        /// start at logon too, and then a run this task starts while the logon copy is still open is a second copy;
        /// GPAL.StartedAt tells them apart. WithRunAt(RunAt.Never) removes both.
        /// <br/><br/>
        /// GPAL.StartedAt is RunAt.Scheduled when this task started the run. The task starts the program with the argument
        /// --gpal-scheduled, which a program reading its own arguments should pass over.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Form
        ///     .WithTitle("CertWatcher")
        ///     .WithRunAt(DateTime.Today.AddDays(30).AddHours(8))
        ///     .ShowDialog();
        /// </code>
        /// </example>
        /// <param name="at">When, in this computer's time; a UTC time is taken to this computer's</param>
        /// <returns>Fluent interface for defining your GPAL form</returns>
        public IAllowFormSettingsAndActions WithRunAt(DateTime at)
        {
            GPALStartup.RegisterAt(at, this);

            return this;
        }
    }
}
