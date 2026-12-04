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
using System.IO;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// Endpoint URLs, redirect URIs, and protocol field names used by the credential service handlers.<br/>
    /// Holds protocol/endpoint configuration only - never secrets. Loaded from and saved to ./credentialsConfig.json via Load()/Save().
    /// </summary>
    public class CredentialsConfig
    {
        // Every public string here is an endpoint, a redirect or a field name, none of which works as null, so a null loaded
        // from the file is ignored and the default stays.
        private static string ConfigFilePath { get; set; } = "./credentialsConfig.json";

        /// <summary>
        /// When true, the OAuth authorization code is retrieved by polling GPALRESTAPI's get-access-token endpoint after the redirect; when false, the user is prompted to paste the auth code manually.
        /// </summary>
        public bool UseRestRedirect { get; set; } = true;  // passthru redirect to GPALRESTAPI vs manual auth url where the user gets an authcode string

        // Google
        /// <summary>
        /// Base URL for Google's OAuth consent/authorization page.
        /// </summary>
        public string GoogleConsentBase { get => googleConsentBase; set => googleConsentBase = value ?? googleConsentBase; }
        private string googleConsentBase = "https://accounts.google.com";
        /// <summary>
        /// Base URL for Google's OAuth token endpoint.
        /// </summary>
        public string GoogleAuthBase { get => googleAuthBase; set => googleAuthBase = value ?? googleAuthBase; }
        private string googleAuthBase = "https://oauth2.googleapis.com";
        /// <summary>
        /// Path of Google's OAuth token endpoint, appended to GoogleAuthBase.
        /// </summary>
        public string GoogleAuthEndpoint { get => googleAuthEndpoint; set => googleAuthEndpoint = value ?? googleAuthEndpoint; }
        private string googleAuthEndpoint = "/token";
        /// <summary>
        /// Redirect URI used for the manual (out-of-band) Google OAuth flow.
        /// </summary>
        public string GoogleRedirectUri { get => googleRedirectUri; set => googleRedirectUri = value ?? googleRedirectUri; }
        private string googleRedirectUri = "urn:ietf:wg:oauth:2.0:oob";
        /// <summary>
        /// Redirect URI used when UseRestRedirect is true; GPALRESTAPI listens here for the OAuth callback.
        /// </summary>
        public string GoogleRestRedirectUri { get => googleRestRedirectUri; set => googleRestRedirectUri = value ?? googleRestRedirectUri; }
        private string googleRestRedirectUri = "http://localhost:3000/access-token";
        /// <summary>
        /// Query string key under which Google returns the authorization code.
        /// </summary>
        public string GoogleAuthCodeKey { get => googleAuthCodeKey; set => googleAuthCodeKey = value ?? googleAuthCodeKey; }
        private string googleAuthCodeKey = "code";
        /// <summary>
        /// Token endpoint used when exchanging a Google service-account JWT for an access token.
        /// </summary>
        public string GoogleServiceAccountTokenUri { get => googleServiceAccountTokenUri; set => googleServiceAccountTokenUri = value ?? googleServiceAccountTokenUri; }
        private string googleServiceAccountTokenUri = "https://oauth2.googleapis.com/token";

        // Azure
        /// <summary>
        /// Base URL for the Azure AD (Microsoft Entra ID) OAuth token endpoint.
        /// </summary>
        public string AzureAuthBase { get => azureAuthBase; set => azureAuthBase = value ?? azureAuthBase; }
        private string azureAuthBase = "https://login.microsoftonline.com/common";
        /// <summary>
        /// Path of the Azure AD OAuth token endpoint, appended to AzureAuthBase.
        /// </summary>
        public string AzureAuthEndpoint { get => azureAuthEndpoint; set => azureAuthEndpoint = value ?? azureAuthEndpoint; }
        private string azureAuthEndpoint = "/oauth2/v2.0/token";
        /// <summary>
        /// Redirect URI used for the manual (out-of-band) Azure OAuth flow.
        /// </summary>
        public string AzureRedirectUri { get => azureRedirectUri; set => azureRedirectUri = value ?? azureRedirectUri; }
        private string azureRedirectUri = "urn:ietf:wg:oauth:2.0:oob";

        // AWS Cognito
        /// <summary>
        /// Base URL of your AWS Cognito hosted UI domain. Must be replaced with your actual Cognito domain.
        /// </summary>
        public string AWSAuthBase { get => awsAuthBase; set => awsAuthBase = value ?? awsAuthBase; } // Replace with your Cognito domain
        private string awsAuthBase = "https://your-domain.auth.{region}.amazoncognito.com";
        /// <summary>
        /// Path of the AWS Cognito OAuth token endpoint, appended to AWSAuthBase.
        /// </summary>
        public string AWSAuthEndpoint { get => awsAuthEndpoint; set => awsAuthEndpoint = value ?? awsAuthEndpoint; }
        private string awsAuthEndpoint = "/oauth2/token";
        /// <summary>
        /// Redirect URI used for the manual (out-of-band) AWS Cognito OAuth flow.
        /// </summary>
        public string AWSRedirectUri { get => awsRedirectUri; set => awsRedirectUri = value ?? awsRedirectUri; }
        private string awsRedirectUri = "urn:ietf:wg:oauth:2.0:oob";

        // Bitwarden
        /// <summary>
        /// Base URL for the Bitwarden identity (token) service.
        /// </summary>
        public string BitwardenAuthBase { get => bitwardenAuthBase; set => bitwardenAuthBase = value ?? bitwardenAuthBase; }
        private string bitwardenAuthBase = "https://identity.bitwarden.com";
        /// <summary>
        /// Base URL for the Bitwarden public vault API.
        /// </summary>
        public string BitwardenVaultBase { get => bitwardenVaultBase; set => bitwardenVaultBase = value ?? bitwardenVaultBase; }
        private string bitwardenVaultBase = "https://api.bitwarden.com";
        /// <summary>
        /// Path of the Bitwarden OAuth token endpoint, appended to BitwardenAuthBase.
        /// </summary>
        public string BitwardenAuthEndpoint { get => bitwardenAuthEndpoint; set => bitwardenAuthEndpoint = value ?? bitwardenAuthEndpoint; }
        private string bitwardenAuthEndpoint = "/connect/token";
        /// <summary>
        /// Path of the Bitwarden vault items endpoint, appended to BitwardenVaultBase.
        /// </summary>
        public string BitwardenVaultEndpoint { get => bitwardenVaultEndpoint; set => bitwardenVaultEndpoint = value ?? bitwardenVaultEndpoint; }
        private string bitwardenVaultEndpoint = "/public/vault/items";

        // Shared
        /// <summary>
        /// HTTP header name used to send the bearer access token.
        /// </summary>
        public string AuthorizationHeader { get => authorizationHeader; set => authorizationHeader = value ?? authorizationHeader; }
        private string authorizationHeader = "Authorization";
        /// <summary>
        /// Form field key for the OAuth grant_type parameter.
        /// </summary>
        public string GrantTypeKey { get => grantTypeKey; set => grantTypeKey = value ?? grantTypeKey; }
        private string grantTypeKey = "grant_type";
        /// <summary>
        /// Default OAuth grant_type value (resource owner password credentials).
        /// </summary>
        public string GrantTypeValue { get => grantTypeValue; set => grantTypeValue = value ?? grantTypeValue; }
        private string grantTypeValue = "password";
        /// <summary>
        /// Form field key for the username parameter.
        /// </summary>
        public string UsernameKey { get => usernameKey; set => usernameKey = value ?? usernameKey; }
        private string usernameKey = "username";
        /// <summary>
        /// Form field key for the password parameter.
        /// </summary>
        public string PasswordKey { get => passwordKey; set => passwordKey = value ?? passwordKey; }
        private string passwordKey = "password";
        /// <summary>
        /// Form field key for the OAuth client_id parameter.
        /// </summary>
        public string ClientIdKey { get => clientIdKey; set => clientIdKey = value ?? clientIdKey; }
        private string clientIdKey = "client_id";
        /// <summary>
        /// Form field key for the OAuth client_secret parameter.
        /// </summary>
        public string ClientSecretKey { get => clientSecretKey; set => clientSecretKey = value ?? clientSecretKey; }
        private string clientSecretKey = "client_secret";
        /// <summary>
        /// Query parameter key used when searching a vault for an item.
        /// </summary>
        public string SearchKey { get => searchKey; set => searchKey = value ?? searchKey; }
        private string searchKey = "search";
        /// <summary>
        /// JSON field key under which an OAuth token response returns the access token.
        /// </summary>
        public string AccessTokenKey { get => accessTokenKey; set => accessTokenKey = value ?? accessTokenKey; }
        private string accessTokenKey = "access_token";

        /// <summary>
        /// Loads the credentials config, falling back to defaults if the file is missing or invalid. Only
        /// <see cref="Save"/> writes the file.
        /// If <paramref name="file"/> is provided it becomes the new default path for this session.
        /// </summary>
        public static CredentialsConfig Load(GPALFile file = null)
        {
            CredentialsConfig retVal = new CredentialsConfig();

            if (file != null) ConfigFilePath = file.Filename;
            if (true == File.Exists(ConfigFilePath))
            {
                CredentialsConfig loaded = ReadFile(ConfigFilePath);

                if (null == loaded)
                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{ConfigFilePath}] could not be read, so the default credentials config is used");
                else
                    retVal = loaded;
            }
            else if (file != null)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"No credentials config file at [{ConfigFilePath}], so the default credentials config is used");

            return retVal;
        }

        /// <summary>
        /// Writes the config file for editing: the values already in the file, and the defaults for the rest.
        /// A file that cannot be read is left as it is, so its values are never lost.
        /// If <paramref name="file"/> is provided it becomes the new default path for this session.
        /// </summary>
        public static void Save(GPALFile file = null)
        {
            if (file != null) ConfigFilePath = file.Filename;

            CredentialsConfig toWrite = new CredentialsConfig();

            if (true == File.Exists(ConfigFilePath))
                toWrite = ReadFile(ConfigFilePath);

            if (null == toWrite)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{ConfigFilePath}] could not be read, so it was not saved over");
            else
                GPAL.Converter
                    .WithInput(toWrite)
                    .SaveTo((GPALFile)ConfigFilePath);
        }

        // Reads the file over the defaults. Null when the file cannot be read.
        private static CredentialsConfig ReadFile(string path)
        {
            CredentialsConfig retVal = null;

            try
            {
                CredentialsConfig given = new CredentialsConfig();
                CredentialsConfig loaded = given;
                GPAL.Converter
                    .WithInput((GPALFile)path)
                    .SaveTo(ref loaded);

                // A file the converter cannot read leaves the object it was given in place; the converter has published
                // why. An empty file converts to nothing, which means the defaults.
                if (false == ReferenceEquals(given, loaded))
                    retVal = loaded ?? new CredentialsConfig();
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Failed to load credentials config from [{path}]", ex: ex);
            }

            return retVal;
        }
    }
}
