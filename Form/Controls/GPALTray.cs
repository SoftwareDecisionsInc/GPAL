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
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using static GenerallyPositive.Enums;

namespace GenerallyPositive.GPALForm
{
    /// <summary>
    /// An icon in the Windows notification area, the system tray: a tooltip, a right-click menu of
    /// <see cref="GPALBarItem"/>s, callbacks for a click, a double-click and a balloon click, and balloons, which
    /// Windows 10 and 11 show as notifications.<br/>
    /// Every setting can be changed while the icon shows, so the tooltip can say what the program is doing. Any
    /// thread may call it; the call is carried to the thread that owns the icon, which is the form's when the program
    /// has a form, so the callbacks run on the form's thread too. The icon leaves the tray when the program ends.
    /// </summary>
    /// <example>
    /// <code>
    /// static GPALBarItem exitItem = (GPALBarItem)GPAL.BarItem
    ///     .WithText("Exit")
    ///     .WithCallback&lt;EventHandler&gt;(ExitHandler)
    ///     .ToGPALObject();
    ///
    /// static IGPALTray tray = GPAL.Tray
    ///     .WithText("FilingWatcher")
    ///     .WithItem(exitItem)
    ///     .WithBalloonTitle("New filing")
    ///     .ToGPALObject();
    ///
    /// tray
    ///     .Show()
    ///     .ShowBalloon("[TSLA] filed an [8-K]");
    /// </code>
    /// </example>
    public class GPALTray : IGPALTray, IAllowTrayForEvent
    {
        /// <summary>The longest tooltip Windows takes; NotifyIcon throws past it</summary>
#if NET
        private const int MAX_TEXT = 127;
#else
        private const int MAX_TEXT = 63;
#endif
        /// <summary>How long a balloon asks to stay up; Windows 10 and 11 use their own setting instead</summary>
        private const int BALLOON_MS = 10_000;

        /// <summary>The program's own icon or the GPAL robot head, made once for every tray that sets none</summary>
        private static readonly Lazy<Icon> defaultIcon = new Lazy<Icon>(() => GPALFormForm.DefaultIcon() ?? SystemIcons.Application);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        /// <summary>The icon set by WithIcon; null shows the default</summary>
        private Icon icon;
        private string text = string.Empty;
        private string balloonTitle = string.Empty;
        private ToolTipIcon balloonIcon = ToolTipIcon.Info;

        /// <summary>The right-click menu, in order; null is a separator</summary>
        private readonly List<GPALBarItem> items = new List<GPALBarItem>();

        /// <summary>The callbacks and the event each is for; a new one is for the double-click until ForEvent says otherwise</summary>
        private readonly List<(ControlEventType EventType, EventHandler Handler)> callbacks = new List<(ControlEventType EventType, EventHandler Handler)>();

        private NotifyIcon notifyIcon;

        /// <summary>The menu items this tray's current menu holds, so a bar item on no form follows the tray's newest copy</summary>
        private HashSet<object> madeItems = new HashSet<object>();

        /// <summary>True when the items changed since the menu was built</summary>
        private bool menuChanged = true;

        /// <summary>A window on the thread that owns the icon, so a call from any other thread can be carried there</summary>
        private Control owner;

        /// <summary>The form given WithMinimizeToTray, whose thread owns the icon</summary>
        private Control form;

        /// <summary>Held while the icon is made without a form, so two threads cannot make two icons</summary>
        private readonly object creating = new object();

        /// <summary>Set when Hide takes the icon away, for ShowDialog to return</summary>
        private readonly ManualResetEvent hidden = new ManualResetEvent(true);

        /// <summary>The message loop ShowDialog runs when the icon lives on the calling thread</summary>
        private ApplicationContext dialogLoop;

        /// <summary>True when the icon has a thread of its own, made because no form or Windows Forms thread showed it</summary>
        private bool ownThread;

        internal GPALTray()
        { }

        /// <summary>
        /// Returns this tray icon, so it can be held and shown, changed and hidden again.
        /// </summary>
        /// <returns>This tray icon</returns>
        public IGPALTray ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// The icon shown in the tray. An .ico is used as it is; any other picture (.png, .jpg, .bmp) is made into one.
        /// Without it the tray shows the program's own icon when its project sets ApplicationIcon, and the GPAL robot
        /// head otherwise.
        /// </summary>
        /// <param name="iconFile">The .ico, or a picture to make one from</param>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions WithIcon(GPALFile iconFile)
        {
            string path = iconFile?.Filename;
            Icon loaded = null;

            if (false == System.IO.File.Exists(path))
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Icon [{path}] was not found, the tray keeps the icon it has", this, GPALObjectType.GPALForm);
            else
            {
                try
                {
                    loaded = LoadIcon(path);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is OutOfMemoryException || ex is ExternalException)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Icon [{path}] is not a picture Windows can read, the tray keeps the icon it has", this, GPALObjectType.GPALForm, ex);
                }
            }

            if (null != loaded)
            {
                Icon previous = icon;

                icon = loaded;
                OnIconThread(ApplyLook);
                previous?.Dispose();
            }

            return this;
        }
        /// <summary>
        /// The tooltip shown when the mouse rests on the icon. Windows takes 127 characters on .NET 10 and 63 on .NET
        /// Framework; longer text is cut to fit.
        /// </summary>
        /// <param name="tooltip">The text to show</param>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions WithText(string tooltip)
        {
            string wanted = tooltip ?? string.Empty;

            if (MAX_TEXT < wanted.Length)
            {
                // never end on the first half of a character made of two
                int keep = true == char.IsHighSurrogate(wanted[MAX_TEXT - 1]) ? MAX_TEXT - 1 : MAX_TEXT;

                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"The tray tooltip is [{wanted.Length}] characters and Windows takes [{MAX_TEXT}], so it was cut to fit", this, GPALObjectType.GPALForm);
                wanted = wanted.Substring(0, keep);
            }

            text = wanted;
            OnIconThread(ApplyLook);

            return this;
        }
        /// <summary>
        /// Adds an item to the icon's right-click menu. Its WithCallback handler runs when it is clicked.
        /// </summary>
        /// <param name="item">The bar item to add</param>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions WithItem(GPALBarItem item)
        {
            if (null == item)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "WithItem was given no item, so the tray menu is unchanged", this, GPALObjectType.GPALForm);
            else
            {
                items.Add(item);
                menuChanged = true;
                OnIconThread(ApplyMenu);
            }

            return this;
        }
        /// <summary>
        /// Adds a separator line to the icon's right-click menu.
        /// </summary>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions WithSeparator()
        {
            items.Add(null);
            menuChanged = true;
            OnIconThread(ApplyMenu);

            return this;
        }
        /// <summary>
        /// A handler for the icon. It runs on a double-click unless ForEvent names ControlEventType.Click or
        /// ControlEventType.BalloonClick instead. A right-click always opens the menu.
        /// </summary>
        /// <param name="handler">The handler to run</param>
        /// <returns>Fluent interface to name the event or define more tray settings</returns>
        public IAllowTrayForEvent WithCallback(EventHandler handler)
        {
            if (null == handler)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "WithCallback was given no handler, so nothing was added", this, GPALObjectType.GPALForm);
            else
                lock (callbacks)
                    callbacks.Add((ControlEventType.DoubleClick, handler));

            return this;
        }
        /// <summary>
        /// Moves the handler added last to another event: ControlEventType.Click for a left click,
        /// ControlEventType.DoubleClick, or ControlEventType.BalloonClick for a click on a balloon.
        /// </summary>
        /// <param name="eventType">Click, DoubleClick or BalloonClick</param>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions ForEvent(ControlEventType eventType)
        {
            bool known = ControlEventType.Click == eventType || ControlEventType.DoubleClick == eventType || ControlEventType.BalloonClick == eventType;

            lock (callbacks)
            {
                if (0 == callbacks.Count)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"ForEvent [{eventType}] has no handler before it. Add one with WithCallback first", this, GPALObjectType.GPALForm);
                else if (false == known)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"A tray icon has no [{eventType}] event; it takes Click, DoubleClick and BalloonClick. The handler stays on the double-click", this, GPALObjectType.GPALForm);
                else
                    callbacks[callbacks.Count - 1] = (eventType, callbacks[callbacks.Count - 1].Handler);
            }

            return this;
        }
        /// <summary>
        /// The title over every balloon's message. Without it the balloon shows the message alone.
        /// </summary>
        /// <param name="title">The title</param>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions WithBalloonTitle(string title)
        {
            balloonTitle = title ?? string.Empty;

            return this;
        }
        /// <summary>
        /// The symbol on every balloon: Info, Warning, Error or None. Info without it.
        /// </summary>
        /// <param name="toolTipIcon">Info, Warning, Error or None</param>
        /// <returns>Fluent interface to define more tray settings or show it</returns>
        public IAllowTraySettingsAndActions WithBalloonIcon(ToolTipIcon toolTipIcon)
        {
            balloonIcon = toolTipIcon;

            return this;
        }
        /// <summary>
        /// Puts the icon in the tray and returns. A program with a GPAL form keeps running on the form's ShowDialog; a
        /// program without one ends with ShowDialog here, so it stays in the tray.
        /// </summary>
        /// <returns>Fluent interface to show a balloon, change the tray or hide it</returns>
        public IAllowTraySettingsAndActions Show()
        {
            EnsureIcon();

            hidden.Reset();
            OnIconThread(() =>
            {
                ApplyLook();
                ApplyMenu();
                notifyIcon.Visible = true;
            });

            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"The tray icon [{text}] is showing", this, GPALObjectType.GPALForm);

            return this;
        }
        /// <summary>
        /// Puts the icon in the tray and waits until Hide takes it away, usually from a menu item's handler. For a
        /// program with no form, so it keeps running in the tray; one with a GPAL form calls Show and ends with the
        /// form's ShowDialog.
        /// </summary>
        /// <returns>Fluent interface to show it again</returns>
        public IAllowTraySettingsAndActions ShowDialog()
        {
            Show();

            // a thread running a form's message loop must not stop to wait, or the form freezes
            if (true == System.Windows.Forms.Application.MessageLoop && false == ownThread)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "ShowDialog was called while a form is up on this thread. The icon is showing, and the form's ShowDialog keeps the program running", this, GPALObjectType.GPALForm);
            else if (true == System.Windows.Forms.Application.MessageLoop || (true == ownThread && false == owner.InvokeRequired))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "ShowDialog was called from a thread that runs the tray or a form, which cannot stop to wait. The icon is showing", this, GPALObjectType.GPALForm);
            else if (true == owner.InvokeRequired)
                hidden.WaitOne();   // the icon's own thread keeps its menu and clicks working
            else
            {
                dialogLoop = new ApplicationContext();
                System.Windows.Forms.Application.Run(dialogLoop);
                dialogLoop = null;
            }

            return this;
        }
        /// <summary>
        /// Shows a balloon from the icon with the title set by WithBalloonTitle. Windows 10 and 11 show it as a
        /// notification, which also goes to the notification center. The icon is put in the tray first if it is not
        /// there.
        /// </summary>
        /// <param name="message">The text of the balloon</param>
        /// <returns>Fluent interface to show another, change the tray or hide it</returns>
        public IAllowTraySettingsAndActions ShowBalloon(string message)
        {
            if (true == string.IsNullOrWhiteSpace(message))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR, "ShowBalloon was given no message, and Windows shows no balloon without one", this, GPALObjectType.GPALForm);
            else
            {
                if (true == hidden.WaitOne(0))
                    Show();

                OnIconThread(() => notifyIcon.ShowBalloonTip(BALLOON_MS, balloonTitle, message, balloonIcon));

                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"The tray showed a balloon: [{message}]", this, GPALObjectType.GPALForm);
            }

            return this;
        }
        /// <summary>
        /// Takes the icon out of the tray, and ends ShowDialog when it is waiting. Show puts it back.
        /// </summary>
        /// <returns>Fluent interface to show it again</returns>
        public IAllowTraySettingsAndActions Hide()
        {
            OnIconThread(() =>
            {
                notifyIcon.Visible = false;
                dialogLoop?.ExitThread();
            });
            hidden.Set();

            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"The tray icon [{text}] is hidden", this, GPALObjectType.GPALForm);

            return this;
        }

        /// <summary>
        /// For GPALForm.WithMinimizeToTray: the form's thread owns the icon, and a double-click on the icon runs the
        /// handler that brings the form back.
        /// </summary>
        /// <param name="trayForm">The form that goes to the tray</param>
        /// <param name="restore">What brings the form back</param>
        internal void ForForm(Control trayForm, EventHandler restore)
        {
            form = trayForm;

            lock (callbacks)
                callbacks.Add((ControlEventType.DoubleClick, restore));
        }

        /// <summary>
        /// Makes the icon once, on the thread that should own it: the form's when there is one, so the callbacks run
        /// where the form's controls live; else the calling thread when it runs Windows Forms; else a thread of its
        /// own with a message loop, so the menu and clicks work in a program with no form.
        /// </summary>
        private void EnsureIcon()
        {
            Control host = null != form && true == form.IsHandleCreated ? form : FirstForm();

            if (null != host)
                host.Invoke((Action)(() =>
                {
                    if (null == notifyIcon)
                        BuildIcon();
                }));
            else
                lock (creating)
                {
                    if (null == notifyIcon && SynchronizationContext.Current is WindowsFormsSynchronizationContext)
                        BuildIcon();
                    else if (null == notifyIcon)
                        StartOwnThread();
                }
        }
        /// <summary>
        /// The first open form whose window exists, or null in a program with none.
        /// </summary>
        /// <returns>The form, or null</returns>
        private static Control FirstForm()
        {
            Control found = null;

            try
            {
                foreach (System.Windows.Forms.Form open in System.Windows.Forms.Application.OpenForms)
                    if (null == found && true == open.IsHandleCreated)
                        found = open;
            }
            catch (InvalidOperationException)
            {
                // a form opened or closed on its own thread while this one read the list; the icon is made without one
                found = null;
            }

            return found;
        }
        /// <summary>
        /// Makes the icon on a thread of its own that runs a message loop for as long as the program does.
        /// </summary>
        private void StartOwnThread()
        {
            ownThread = true;

            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                Thread thread = new Thread(() =>
                {
                    BuildIcon();
                    ready.Set();
                    System.Windows.Forms.Application.Run();
                });

                thread.IsBackground = true;
                thread.SetApartmentState(ApartmentState.STA);
                thread.Name = "GPAL tray";
                thread.Start();
                ready.WaitOne();
            }
        }
        /// <summary>
        /// Makes the icon and the window calls are carried to, on the current thread, and takes the icon out of the
        /// tray when the program ends so no dead icon is left behind.
        /// </summary>
        private void BuildIcon()
        {
            Control marshal = new Control();
            _ = marshal.Handle;   // the window exists from here, so Invoke can reach this thread

            NotifyIcon made = new NotifyIcon();
            made.MouseClick += (sender, e) => RaiseTrayEvent(MouseButtons.Left == e.Button ? ControlEventType.Click : ControlEventType.Default, sender);
            made.MouseDoubleClick += (sender, e) => RaiseTrayEvent(MouseButtons.Left == e.Button ? ControlEventType.DoubleClick : ControlEventType.Default, sender);
            made.BalloonTipClicked += (sender, e) => RaiseTrayEvent(ControlEventType.BalloonClick, sender);

            AppDomain.CurrentDomain.ProcessExit += (sender, e) => made.Visible = false;

            owner = marshal;
            notifyIcon = made;
        }
        /// <summary>
        /// Runs every handler added for the event.
        /// </summary>
        /// <param name="eventType">Click, DoubleClick or BalloonClick; Default runs none</param>
        /// <param name="sender">The NotifyIcon</param>
        private void RaiseTrayEvent(ControlEventType eventType, object sender)
        {
            (ControlEventType EventType, EventHandler Handler)[] current;

            lock (callbacks)
                current = callbacks.ToArray();

            foreach ((ControlEventType EventType, EventHandler Handler) callback in current)
                if (eventType == callback.EventType)
                    callback.Handler(sender, EventArgs.Empty);
        }
        /// <summary>
        /// Puts the icon and the tooltip on the icon once it exists.
        /// </summary>
        private void ApplyLook()
        {
            if (null != notifyIcon)
            {
                notifyIcon.Icon = icon ?? defaultIcon.Value;
                notifyIcon.Text = text;
            }
        }
        /// <summary>
        /// Builds the right-click menu from the items once the icon exists, and disposes the menu it replaces. Only
        /// a change to the items rebuilds it, so an open menu stays open while the tooltip changes.
        /// </summary>
        private void ApplyMenu()
        {
            if (null != notifyIcon && true == menuChanged)
            {
                ContextMenuStrip menu = null;
                HashSet<object> made = new HashSet<object>();

                if (0 < items.Count)
                {
                    menu = new ContextMenuStrip();

                    foreach (GPALBarItem item in items)
                        menu.Items.Add(null == item ? (ToolStripItem)new ToolStripSeparator() : MenuItem(item, made));
                }

                ContextMenuStrip old = notifyIcon.ContextMenuStrip;
                notifyIcon.ContextMenuStrip = menu;
                old?.Dispose();

                madeItems = made;
                menuChanged = false;
            }
        }
        /// <summary>
        /// A menu item for a bar item: its text, image and tooltip, whether it can be clicked, and its handlers. Click
        /// and Default handlers run on a click, DoubleClick handlers on a double-click. A bar item that is on no form
        /// menu follows its Enabled setting in the tray; one that is on a form keeps following the form's copy.
        /// </summary>
        /// <param name="item">The bar item</param>
        /// <param name="made">The new menu's items, to add this one to</param>
        /// <returns>The menu item</returns>
        private ToolStripMenuItem MenuItem(GPALBarItem item, HashSet<object> made)
        {
            ToolStripMenuItem menuItem = new ToolStripMenuItem(item.Text);

            if (null != item.Image)
                menuItem.Image = item.Image;
            if (false == string.IsNullOrWhiteSpace(item.ToolTipText))
                menuItem.ToolTipText = item.ToolTipText;

            foreach ((ControlEventType EventType, Delegate Handler) callback in item.Callbacks)
            {
                if (null != callback.Handler && (ControlEventType.Default == callback.EventType || ControlEventType.Click == callback.EventType))
                    menuItem.Click += (EventHandler)callback.Handler;
                else if (null != callback.Handler && ControlEventType.DoubleClick == callback.EventType)
                    menuItem.DoubleClick += (EventHandler)callback.Handler;
            }

            menuItem.Enabled = item.IsEnabled;

            if (null == item.WindowsControl || true == madeItems.Contains(item.WindowsControl))
                item.WindowsControl = menuItem;
            made.Add(menuItem);

            return menuItem;
        }
        /// <summary>
        /// A picture file as an icon: an .ico as it is, anything else made into one, with the bitmap's own handle
        /// freed once the icon holds a copy.
        /// </summary>
        /// <param name="path">The file</param>
        /// <returns>The icon</returns>
        private static Icon LoadIcon(string path)
        {
            Icon result;

            if (true == path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                result = new Icon(path);
            else
                using (Bitmap picture = new Bitmap(path))
                {
                    IntPtr handle = picture.GetHicon();

                    using (Icon borrowed = Icon.FromHandle(handle))
                        result = (Icon)borrowed.Clone();

                    DestroyIcon(handle);
                }

            return result;
        }
        /// <summary>
        /// Runs the action on the thread that owns the icon, waiting for it, or does nothing before the icon exists.
        /// </summary>
        /// <param name="action">What to do to the icon</param>
        private void OnIconThread(Action action)
        {
            if (null != owner && true == owner.InvokeRequired)
                owner.Invoke(action);
            else if (null != owner)
                action();
        }

        #region Taskbar button, for WithMinimizeToTray
        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
        }

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
        private class TaskbarList
        { }

        /// <summary>
        /// Takes a window's button off the taskbar, or puts it back, without hiding the window. A form shown with
        /// ShowDialog ends when it is hidden, so a minimized form leaves the taskbar this way instead; Windows already
        /// keeps a minimized window off the screen.
        /// </summary>
        /// <param name="hwnd">The form's window</param>
        /// <param name="onTaskbar">True to put the button back, false to take it off</param>
        internal static void SetTaskbarButton(IntPtr hwnd, bool onTaskbar)
        {
            ITaskbarList taskbar = (ITaskbarList)new TaskbarList();

            taskbar.HrInit();
            if (true == onTaskbar)
                taskbar.AddTab(hwnd);
            else
                taskbar.DeleteTab(hwnd);

            Marshal.ReleaseComObject(taskbar);
        }
        #endregion
    }
}
