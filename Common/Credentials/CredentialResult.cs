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
    /// A single username/password pair retrieved from a password manager vault or supplied directly, ready to be added as a row to a GPALGrid.
    /// </summary>
    internal class CredentialResult
    {
        /// <summary>
        /// Retrieved or supplied username/login.
        /// </summary>
        public string Username { get; }
        /// <summary>
        /// Retrieved or supplied password.
        /// </summary>
        public string Password { get; }

        public CredentialResult(string username, string password)
        {
            Username = username;
            Password = password;
        }
    }
}
