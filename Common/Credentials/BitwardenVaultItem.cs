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
    /// A single item in a Bitwarden vault response.
    /// </summary>
    internal class BitwardenVaultItem
    {
        /// <summary>
        /// Login details for this vault item, or null if it is not a login item.
        /// </summary>
        public BitwardenLogin Login { get; set; }
    }
}
