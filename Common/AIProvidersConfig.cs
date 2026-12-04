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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// Per-provider connection definition: base URL, endpoint, default model, auth style, and any
    /// extra headers. Stored in AIProvidersConfig.yaml; built-in defaults cover XAI, OpenAI, Anthropic.
    /// </summary>
    public class AIProviderDefinition
    {
        public string Name { get; set; }
        public string BaseUrl { get; set; }
        public string ChatEndpoint { get; set; }
        public string DefaultModel { get; set; }
        public string AuthHeader { get; set; }
        public string AuthPrefix { get; set; }
        public string ResponseFormat { get; set; }
        public Dictionary<string, string> AdditionalHeaders { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>
    /// Loads and saves the AI provider definitions used by GPAL.AI.WithProvider.
    /// Stored as ./AIProvidersConfig.yaml. Built-in defaults for XAI, OpenAI, and Anthropic are always
    /// available even without a config file; a provider in the file replaces the built-in one of the same name, and
    /// any other provider in the file is added. Loaded on startup if the file exists.
    /// </summary>
    public class AIProvidersConfig
    {
        private static string ConfigFilePath = "./AIProvidersConfig.yaml";

        public static AIProvidersConfig Current { get; private set; } = Default();

        public List<AIProviderDefinition> Providers { get; set; } = new List<AIProviderDefinition>();

        public AIProviderDefinition Find(AIProviderType type) =>
            Providers.FirstOrDefault(p => string.Equals(p.Name, type.Name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Loads AI provider definitions from AIProvidersConfig.yaml (or a custom path).
        /// When the file is missing or invalid the providers already in use are kept. Only <see cref="Save"/> writes the file;
        /// a named file that is missing publishes a WARNING.
        /// </summary>
        public static AIProvidersConfig Load(GPALFile file = null)
        {
            AIProvidersConfig retVal = Current;

            if (file != null) ConfigFilePath = file.Filename;
            if (true == File.Exists(ConfigFilePath))
            {
                try
                {
                    AIProvidersConfig given = new AIProvidersConfig();
                    AIProvidersConfig loaded = given;
                    GPAL.Converter
                        .WithInput((GPALFile)ConfigFilePath)
                        .SaveTo(ref loaded);

                    // A file the converter cannot read leaves the object it was given in place.
                    if (true == ReferenceEquals(given, loaded))
                        GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{ConfigFilePath}] could not be read, so the providers already in use are kept");
                    else if (loaded?.Providers != null && loaded.Providers.Any(p => null != p))
                    {
                        // An empty entry in the file is not a provider.
                        loaded.Providers = loaded.Providers.Where(p => null != p).ToList();

                        // A built-in provider the file does not name is kept.
                        foreach (AIProviderDefinition builtIn in Default().Providers)
                            if (false == loaded.Providers.Any(p => string.Equals(p.Name, builtIn.Name, StringComparison.OrdinalIgnoreCase)))
                                loaded.Providers.Add(builtIn);

                        Current = loaded;
                        GPAL.PublishSimpleEvent(GPALEventType.INFO, $"[{ConfigFilePath}] loaded ([{loaded.Providers.Count}] AI provider(s)).");
                        retVal = loaded;
                    }
                    else if (null != loaded)
                        GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{ConfigFilePath}] lists no AI providers, so the providers already in use are kept");
                }
                catch (Exception ex)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Failed to load [{ConfigFilePath}], so the providers already in use are kept", ex: ex);
                }
            }
            else if (file != null)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"No AI providers file at [{ConfigFilePath}], so the providers already in use are kept");

            return retVal;
        }

        /// <summary>
        /// Saves this configuration to AIProvidersConfig.yaml (or a custom path).
        /// </summary>
        public void Save(GPALFile file = null)
        {
            if (file != null) ConfigFilePath = file.Filename;
            GPAL.Converter
                .WithInput(this)
                .SaveTo((GPALFile)ConfigFilePath);
        }

        /// <summary>
        /// Called during GPAL startup: loads AIProvidersConfig.yaml if it exists.
        /// No warning if the file is absent; the built-in providers are always available.
        /// </summary>
        internal static void TryAutoLoad()
        {
            if (true == File.Exists(ConfigFilePath))
                Current = Load();
        }

        private static AIProvidersConfig Default() => new AIProvidersConfig
        {
            Providers = new List<AIProviderDefinition>
            {
                new AIProviderDefinition
                {
                    Name = "XAI",
                    BaseUrl = "https://api.x.ai/v1",
                    ChatEndpoint = "/chat/completions",
                    DefaultModel = "grok-2-latest",
                    AuthHeader = "Authorization",
                    AuthPrefix = "Bearer ",
                    ResponseFormat = "openai",
                    AdditionalHeaders = new Dictionary<string, string>()
                },
                new AIProviderDefinition
                {
                    Name = "OpenAI",
                    BaseUrl = "https://api.openai.com/v1",
                    ChatEndpoint = "/chat/completions",
                    DefaultModel = "gpt-4o-mini",
                    AuthHeader = "Authorization",
                    AuthPrefix = "Bearer ",
                    ResponseFormat = "openai",
                    AdditionalHeaders = new Dictionary<string, string>()
                },
                new AIProviderDefinition
                {
                    Name = "Anthropic",
                    BaseUrl = "https://api.anthropic.com/v1",
                    ChatEndpoint = "/messages",
                    DefaultModel = "claude-sonnet-4-6",
                    AuthHeader = "x-api-key",
                    AuthPrefix = "",
                    ResponseFormat = "anthropic",
                    AdditionalHeaders = new Dictionary<string, string> { { "anthropic-version", "2023-06-01" } }
                }
            }
        };
    }
}
