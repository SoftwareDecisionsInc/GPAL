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

using System.Collections.Generic;

namespace GenerallyPositive
{
    /// <summary>
    /// JSON response from the Bitwarden vault items search endpoint.
    /// </summary>
    internal class BitwardenVaultResponse
    {
        /// <summary>
        /// Vault items matching the search.
        /// </summary>
        public List<BitwardenVaultItem> Data { get; set; }
    }
}
