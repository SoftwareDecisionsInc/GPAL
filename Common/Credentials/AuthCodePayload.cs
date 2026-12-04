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
    /// Authorization code (and granted scope) returned by GPALRESTAPI's get-access-token endpoint after a user completes an OAuth redirect.
    /// </summary>
    public class AuthCodePayload
    {
        /// <summary>
        /// OAuth authorization code to exchange for an access token.
        /// </summary>
        public string Code { get; set; }
        /// <summary>
        /// OAuth scope(s) granted along with the authorization code.
        /// </summary>
        public string Scope { get; set; }

        public AuthCodePayload()
        { }
    }
}
