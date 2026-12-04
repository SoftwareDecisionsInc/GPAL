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
    /// A single vault item returned by the 1Password CLI (`op item list --format=json`).
    /// </summary>
    public class OnePasswordItem
    {
        /// <summary>
        /// Unique identifier of the vault item.
        /// </summary>
        public string Id { get; set; }
        /// <summary>
        /// Display title of the vault item.
        /// </summary>
        public string Title { get; set; }
        /// <summary>
        /// Name or ID of the 1Password vault containing this item.
        /// </summary>
        public string Vault { get; set; }           // vault name or id
        /// <summary>
        /// Custom fields (e.g. username, password) belonging to this item.
        /// </summary>
        public List<OnePasswordField> Fields { get; set; } = new List<OnePasswordField>();
        /// <summary>
        /// URLs associated with this item, used for matching against .WithDomain.
        /// </summary>
        public List<OnePasswordUrl> Urls { get; set; }
    }
}
