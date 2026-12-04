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

namespace GenerallyPositive
{
    /// <summary>
    /// Login fields (username, password, and URL) of a Keeper record.
    /// </summary>
    public class KeeperLoginData
    {
        /// <summary>
        /// Stored username/login.
        /// </summary>
        public string Username { get; set; }
        /// <summary>
        /// Stored password.
        /// </summary>
        public string Password { get; set; }
        /// <summary>
        /// URL associated with the login, used for matching against .WithDomain.
        /// </summary>
        public string Url { get; set; }
    }
}
