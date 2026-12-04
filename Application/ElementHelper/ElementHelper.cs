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
using System.Collections.ObjectModel;
using System.Windows.Automation;
using static GenerallyPositive.SelectorSettings;

namespace GenerallyPositive.Application
{
    internal partial class ElementHelper
    {
        delegate ReadOnlyCollection<GPALAutomationElement> FindElementsByDelegate(Application application, SelectorPathEntry selectorPath, bool searchForSelector = true, AutomationElement element = null);
        // virtual keycodes: https://docs.microsoft.com/en-us/windows/win32/inputdev/virtual-key-codes?redirectedfrom=MSDN
        // scan codes: https://en.wikipedia.org/wiki/Scancode
        static byte ScanCode {get; } = 0;

        // to avoid repeat messages for the same selector when waiting for a selector
        static List<string> listOfMessages = new List<string>();
        static Selector lastSelector = null;
        // What the last FindElements on this thread found, with the selector path in full, for WaitFor to publish once
        // its wait is over; the wait's line is the only one that gives the path whole. Per thread, so applications run
        // in parallel do not publish one another's searches
        [ThreadStatic] static string lastFoundFullMessage;
    }
}
