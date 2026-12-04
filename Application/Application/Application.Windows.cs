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

//extern alias mUIA;
using System;
using System.Diagnostics;
// The HiddenDesktop property hides the static HiddenDesktop class, so the class is used through this alias. Browser
// does the same.

namespace GenerallyPositive.Application
{
    public partial class Application
    {
        /// <summary>
        /// Maximize the application to full-screen
        /// </summary>
        public IAllowAllApplicationAndAllSelector Maximize
        {
            get
            {
                ApplicationHelper.ShowWindow(DrivenWindow(), 3);    // 1= SW_NORMAL - show normal, 3 = max, 2 = min
                return this;
            }
        }
        /// <summary>
        /// Minimize the application to the taskbar
        /// </summary>
        public IAllowAllApplicationAndAllSelector Minimize
        {
            get
            {
                ApplicationHelper.ShowWindow(DrivenWindow(), 2);    // 1= SW_NORMAL - show normal, 3 = max, 2 = min
                return this;
            }
        }
        /// <summary>
        /// Restore the application to 'original' size, unminimize
        /// </summary>
        public IAllowAllApplicationAndAllSelector Restore
        {
            get
            {
                ApplicationHelper.ShowWindow(DrivenWindow(), 1);    // 1= SW_NORMAL - show normal, 3 = max, 2 = min
                return this;
            }
        }
        /// <summary>
        /// The handle of RootAutomationElement: the window Open found, or the one WaitForWindow or WaitForWindowRegex
        /// found. Process.MainWindowHandle searches only the desktop GPAL runs on.
        /// </summary>
        /// <returns>Its handle; zero when there is no window</returns>
        private IntPtr DrivenWindow()
        {
            return null == RootAutomationElement ? IntPtr.Zero : new IntPtr(RootAutomationElement.Current.NativeWindowHandle);
        }
        /// <summary>
        /// Resize the window last matched by WaitForWindow to the specified pixel dimensions.
        /// </summary>
        public IAllowAllApplicationAndAllSelector ResizeWindow(int width, int height)
        {
            if (true == InAction(true))
                ApplicationHelper.ResizeWindow(ApplicationSettings.LastWindowHandle, width, height);
            return this;
        }
        /// <summary>
        /// Move the window last matched by WaitForWindow to the specified screen coordinates.
        /// </summary>
        public IAllowAllApplicationAndAllSelector MoveWindow(int x, int y)
        {
            if (true == InAction(true))
                ApplicationHelper.MoveWindow(ApplicationSettings.LastWindowHandle, x, y);
            return this;
        }
        /// <summary>
        /// Switch to any TabControl defined in the current UOW. This will hardware click the tab control if the SelectionItemPattern fails to allow a click
        /// If .WithAllThatMatch is defined on the current UOW, GPAL will attempt to switch to {num}  tabs that matched the Selector(s) in the current UOW.
        /// </summary>
        /// <returns>Fluent interface to write your workflow</returns>
        public IAllowAllActionAndAnySelector SwitchToTab(Selector selector = null)
        {
            if (null != selector) WithSelector(selector);
            if (true == InAction(true))
                ElementHelper.SwitchToTab(this);
            return this;
        }
    }
}
