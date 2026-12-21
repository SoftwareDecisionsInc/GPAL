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
using System.Linq;

namespace GenerallyPositive
{
    /// <summary>
    /// A value a stored procedure hands back: an OUTPUT parameter named with AsOutput, or the return value asked for
    /// with WithReturnValue. It is handed back where it is declared and filled in each time the procedure runs.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Database
    ///     .WithStoredProcedure("CloseMonth")
    ///     .WithDatetimeParameter("month")
    ///     .WithIntegerParameter("rowsMoved").AsOutput(out DatabaseOutput rowsMoved)
    ///     .WithReturnValue(out DatabaseOutput returned)
    ///     .ToGPALObject()
    ///     .WithParameter("2026-12-01")
    ///     .Execute(out int rowsChanged);
    ///
    /// // rowsMoved.Value and returned.Value hold what the procedure gave back
    /// </code>
    /// </example>
    public class DatabaseOutput
    {
        /// <summary>The parameter's name, or RETURN for the return value</summary>
        public string Name { get; internal set; }

        /// <summary>
        /// The value as text from the last run; null until the procedure runs, and when it gave back a null
        /// </summary>
        public string Value
        {
            get
            {
                return Values.LastOrDefault();
            }
        }

        /// <summary>
        /// The value from every run of the last Execute or SaveTo, in order. A Using with several rows runs the
        /// procedure once per row, so it holds one value per row.
        /// </summary>
        public List<string> Values { get; } = new List<string>();

        internal DatabaseOutput(string name)
        {
            Name = name;
        }
    }
}
