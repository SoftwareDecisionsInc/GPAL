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

using System.Text.Json.Serialization;

namespace GenerallyPositive
{
    /// <summary>
    /// JSON response from the AWS Cognito OAuth token endpoint.
    /// </summary>
    public class AWSTokenResponse
    {
        /// <summary>
        /// Bearer access token for calling AWS APIs.
        /// </summary>
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; }

        /// <summary>
        /// Number of seconds until AccessToken expires.
        /// </summary>
        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        /// <summary>
        /// Token used to obtain a new access token once it expires. Cognito may not always return one.
        /// </summary>
        [JsonPropertyName("refresh_token")]
        public string RefreshToken { get; set; }

        /// <summary>
        /// OAuth token type, normally "Bearer".
        /// </summary>
        [JsonPropertyName("token_type")]
        public string TokenType { get; set; }

        /// <summary>
        /// OpenID Connect ID token containing identity claims for the authenticated user.
        /// </summary>
        [JsonPropertyName("id_token")]
        public string IdToken { get; set; }
    }
}
