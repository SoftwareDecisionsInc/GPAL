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

namespace GenerallyPositive.Browser
{
    public class WindowTuple
    {
        public string WindowId { get; set; }
        public string Url { get; set; }
        public int? TabId { get; set; }   // the window's active tab, as OttoMagic names it; null when it names none

        public WindowTuple(string windowId, string url)
        {
            WindowId = windowId;
            Url = url;
        }

        public WindowTuple()
        { }
    }
}
