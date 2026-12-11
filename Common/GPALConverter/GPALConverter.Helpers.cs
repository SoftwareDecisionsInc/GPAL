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
using YamlDotNet.Serialization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;
using System.Collections;
using System.ComponentModel;
using System.Text.RegularExpressions;

namespace GenerallyPositive
{
    public partial class GPALConverter
    {
        /// <summary>
        /// Writes the YAML in OutputData to the file. Added to a file that has content, the file holds one list: the rows
        /// already in it and the rows added, under values:, as a list is written. A list, or a list under values:, gives
        /// its items as rows; a mapping, such as one object, or a value gives itself as one row. Each value keeps the way
        /// it was written, quoted or plain, and each anchored value gets a name no other value has, as two documents or
        /// a name given twice may share one, so every alias names what it named before. An empty document, or one that
        /// holds only a null, gives no row.
        /// A file that cannot be read or added to is left as it was, with an exception event.
        /// </summary>
        /// <param name="filename">The YAML file</param>
        /// <param name="addingToContent">True when the conversion adds to a file that has content</param>
        private void WriteYamlFile(string filename, bool addingToContent)
        {
            bool written = true;

            if (true == addingToContent)
            {
                try
                {
                    YamlStream inFile = new YamlStream();
                    YamlStream added = new YamlStream();
                    inFile.Load(new StringReader(File.ReadAllText(filename)));
                    added.Load(new StringReader(ConverterSettings.OutputData));

                    // every node once, a node an alias names again included, found without following a cycle twice
                    List<YamlNode> NodesOf(YamlStream stream)
                    {
                        List<YamlNode> found = new List<YamlNode>();
                        HashSet<object> seen = new HashSet<object>(ConverterHelper.ReferenceEqualityComparer.Instance);
                        Stack<YamlNode> toVisit = new Stack<YamlNode>(stream.Documents.Select(document => document.RootNode));
                        while (0 < toVisit.Count)
                        {
                            YamlNode node = toVisit.Pop();
                            if (true == seen.Add(node))
                            {
                                found.Add(node);
                                if (node is YamlSequenceNode sequence)
                                    foreach (YamlNode child in sequence.Children)
                                        toVisit.Push(child);
                                else if (node is YamlMappingNode mapping)
                                    foreach (KeyValuePair<YamlNode, YamlNode> entry in mapping.Children)
                                    {
                                        toVisit.Push(entry.Key);
                                        toVisit.Push(entry.Value);
                                    }
                            }
                        }
                        return found;
                    }

                    // the value that holds a name keeps it; another value under that name gets a name of its own
                    Dictionary<string, YamlNode> anchorOwners = new Dictionary<string, YamlNode>();
                    foreach (YamlNode node in NodesOf(inFile).Concat(NodesOf(added)).Where(node => false == node.Anchor.IsEmpty))
                    {
                        string ownName = node.Anchor.Value;
                        int suffix = 2;
                        while (true == anchorOwners.ContainsKey(ownName) && false == ReferenceEquals(anchorOwners[ownName], node))
                            ownName = $"{node.Anchor.Value}{suffix++}";
                        anchorOwners[ownName] = node;
                        node.Anchor = new AnchorName(ownName);
                    }

                    // a list's items are its rows, a list under values: too; an empty document, or one holding only a
                    // plain null (~, null, Null or NULL), gives none, and anything else is one row
                    YamlSequenceNode rows = new YamlSequenceNode(inFile.Documents.Concat(added.Documents)
                        .Where(document => false == (document.RootNode is YamlScalarNode nullRoot && ScalarStyle.Plain == nullRoot.Style && true == nullRoot.Tag.IsEmpty
                            && true == Regex.IsMatch(nullRoot.Value ?? string.Empty, "^(~|null|Null|NULL)?$")))
                        .SelectMany(document => document.RootNode is YamlMappingNode wrapper && 1 == wrapper.Children.Count
                            && wrapper.Children.First().Key is YamlScalarNode wrapperKey && "values" == wrapperKey.Value
                            && wrapper.Children.First().Value is YamlSequenceNode wrappedRows
                                ? wrappedRows.Children
                                : document.RootNode is YamlSequenceNode rowList ? rowList.Children : (IEnumerable<YamlNode>)new[] { document.RootNode })
                        .ToList());
                    rows.Style = SequenceStyle.Block;
                    ConverterSettings.OutputData = new SerializerBuilder().Build().Serialize(new YamlMappingNode(new YamlScalarNode("values"), rows));
                }
                catch (Exception ex)
                {
                    written = false;
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Nothing is added to [{filename}]", this, GPALObjectType.Converter, ex);
                }
            }

            if (true == written)
                File.WriteAllText(filename, ConverterSettings.OutputData);
        }
        /// <summary>
        /// Writes the JSON in OutputData to the file. Added to a file that has content, the file holds one list: the rows
        /// already in it and the rows added, as YAML is added to. A list gives its items as rows; an object or a value
        /// gives itself as one row, and a file of only white space or a null gives none. Each row keeps the text it was
        /// written in, so its numbers, dates and comments stay as they were; a comment before or after the file's
        /// list is not kept.
        /// A file that cannot be read or added to is left as it was, with an exception event.
        /// </summary>
        /// <param name="filename">The JSON file</param>
        /// <param name="addingToContent">True when the conversion adds to a file that has content</param>
        private void WriteJsonFile(string filename, bool addingToContent)
        {
            bool written = true;

            if (true == addingToContent)
            {
                try
                {
                    // where a line and position the json reader gives falls in the text; a line ends at \r\n, \r or \n,
                    // as the reader counts lines
                    int IndexAt(string json, int line, int position)
                    {
                        int lineStart = 0;
                        for (int at = 0, lines = 1; at < json.Length && lines < line; at++)
                            if ('\n' == json[at] || ('\r' == json[at] && (at + 1 == json.Length || '\n' != json[at + 1])))
                            {
                                lines++;
                                lineStart = at + 1;
                            }
                        return lineStart + position;
                    }

                    // the rows of a json text as the text they were written in: a list's items, or the root itself.
                    // The reader checks the text is one json text and finds where its root ends; nothing is written
                    // from what it parsed, so no number or date is changed
                    List<string> RowsOf(string json)
                    {
                        List<string> rows = new List<string>();
                        int start = 0;
                        bool beforeRoot = true;

                        // the root starts after white space and comments; no string comes before it to hold either
                        while (true == beforeRoot && start < json.Length)
                            if (true == char.IsWhiteSpace(json[start]))
                                start++;
                            else if (0 == string.CompareOrdinal(json, start, "//", 0, 2))
                                start = json.IndexOfAny(new[] { '\r', '\n' }, start) < 0 ? json.Length : json.IndexOfAny(new[] { '\r', '\n' }, start);
                            else if (0 == string.CompareOrdinal(json, start, "/*", 0, 2))
                                start = json.IndexOf("*/", start + 2, StringComparison.Ordinal) < 0 ? json.Length : json.IndexOf("*/", start + 2, StringComparison.Ordinal) + 2;
                            else
                                beforeRoot = false;

                        // only white space gives no rows; anything else is for the reader to read, so a file of only
                        // comments, or one the scan read past, is refused rather than taken as empty
                        if (false == string.IsNullOrWhiteSpace(json))
                            using (Newtonsoft.Json.JsonTextReader reader = new Newtonsoft.Json.JsonTextReader(new StringReader(json)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None })
                            {
                                while (true == reader.Read() && Newtonsoft.Json.JsonToken.Comment == reader.TokenType)
                                { }
                                Newtonsoft.Json.Linq.JToken root = Newtonsoft.Json.Linq.JToken.ReadFrom(reader);
                                int end = IndexAt(json, reader.LineNumber, reader.LinePosition);
                                string rootText = end <= json.Length && start < end ? json.Substring(start, end - start) : string.Empty;

                                // nothing but white space and comments may follow the root, as a file of two lists side by
                                // side is not one json text
                                while (true == reader.Read())
                                    if (Newtonsoft.Json.JsonToken.Comment != reader.TokenType)
                                        throw new Newtonsoft.Json.JsonReaderException($"[{filename}] holds more than one json text");

                                // a list or an object found anywhere but where the reader read it is not added to
                                if ((root is Newtonsoft.Json.Linq.JArray && false == (rootText.StartsWith("[") && rootText.EndsWith("]")))
                                    || (root is Newtonsoft.Json.Linq.JObject && false == (rootText.StartsWith("{") && rootText.EndsWith("}")))
                                    || 0 == rootText.Length)
                                    throw new Newtonsoft.Json.JsonReaderException($"[{filename}] could not be read as one json text");

                                if (root is Newtonsoft.Json.Linq.JArray list)
                                {
                                    if (true == list.Children().Any(item => Newtonsoft.Json.Linq.JTokenType.Comment != item.Type))
                                        rows.Add(rootText.Substring(1, rootText.Length - 2).Trim());
                                }
                                else if (Newtonsoft.Json.Linq.JTokenType.Null != root.Type)
                                    rows.Add(rootText);
                            }
                        return rows;
                    }

                    List<string> parts = RowsOf(File.ReadAllText(filename)).Concat(RowsOf(ConverterSettings.OutputData)).ToList();
                    System.Text.StringBuilder all = new System.Text.StringBuilder("[");

                    for (int at = 0; at < parts.Count; at++)
                    {
                        all.Append(Environment.NewLine).Append("  ").Append(parts[at]);
                        // a comma after a line comment would be in the comment, so it goes on a line of its own
                        if (at + 1 < parts.Count)
                            all.Append(parts[at].Split('\n').Last().Contains("//") ? Environment.NewLine + "," : ",");
                    }
                    all.Append(0 < parts.Count ? Environment.NewLine + "]" : "]");
                    ConverterSettings.OutputData = all.ToString();
                }
                catch (Exception ex)
                {
                    written = false;
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Nothing is added to [{filename}]", this, GPALObjectType.Converter, ex);
                }
            }

            if (true == written)
                File.WriteAllText(filename, ConverterSettings.OutputData);
        }
        /// <summary>
        /// Recursively flattens a dictionary or list (e.g. parsed JSON/YAML) into a list of "path=value" strings,
        /// using dot-separated keys and "[index]" segments to represent nesting.
        /// </summary>
        /// <param name="dictOrList">The dictionary, list, or scalar value to flatten</param>
        /// <param name="prefix">The path prefix to prepend to keys at this level (used during recursion)</param>
        /// <returns>A flat list of "path=value" strings representing the hierarchical input</returns>
        private List<string> BuildHierarchicalStrings(dynamic dictOrList, string prefix = "")
        {
            var result = new List<string>();
            if (dictOrList == null) return result;

            // Handle dictionaries (like reporting, uses)
            if (ConverterHelper.IsDictionaryType(dictOrList.GetType()))
            {
                foreach (var kvp in dictOrList)
                {
                    string key = kvp.Key.ToString();
                    dynamic value = kvp.Value;
                    string newPrefix = string.IsNullOrEmpty(prefix) ? "" : $"{prefix}.{key}";

                    // a null value has no type: it is a leaf, below
                    if (null != (object)value && ConverterHelper.IsDictionaryType(value.GetType()))
                    {
                        result.AddRange(BuildHierarchicalStrings(value));
                    }
                    else if (null != (object)value && ConverterHelper.IsEnumerableType(value.GetType()) && typeof(string) != value.GetType())
                    {
                        int index = 0;
                        foreach (var item in value)
                        {
                            string indexedPrefix = $"{newPrefix}[{index}]";
                            // a null item of a list, such as the second of a YAML values: list of a and null, is a null
                            if (null == (object)item)
                                result.Add(null);
                            else
                                result.AddRange(BuildHierarchicalStrings(item));
                            index++;
                        }
                    }
                    else
                    {
                        // Leaf node: add the key-value pair with the full path; a value alone is added as it is, a null as a null,
                        // such as the second item of the json ["a", null] read into a List<string>, and so is the text null
                        // of a csv, tsv, xlsx, grid, xml or html source, which writes a null as that text
                        if (false == string.IsNullOrEmpty(newPrefix))
                            result.Add($"{newPrefix}={value?.ToString() ?? ""}");
                        else
                            result.Add(true == ConverterHelper.IsNullText((object)value) ? null : value?.ToString());
                    }
                }
            }
            // Handle lists (like stored_procs)
            else if (ConverterHelper.IsEnumerableType(dictOrList.GetType()) && dictOrList.GetType() != typeof(string))
            {
                int index = 0;
                foreach (var item in dictOrList)
                {
                    // an item of a list with no path, such as a row of a YAML values: list of lists, is a value alone,
                    // as an item of a list in a dictionary is
                    string indexedPrefix = string.IsNullOrEmpty(prefix) ? "" : $"{prefix}[{index}]";
                    // a null item is a null, such as the second of the YAML list of lists [[a, null]]
                    if (null == (object)item)
                        result.Add(null);
                    else
                        result.AddRange(BuildHierarchicalStrings(item, indexedPrefix));
                    index++;
                }
            }
            else
            {
                // Leaf node: add the key-value pair with the full path; a value with no path, such as one value of a
                // csv row, is added alone, and the text null of a csv, tsv, xlsx, grid, xml or html source, which writes a
                // null as that text, is a null
                if (false == string.IsNullOrEmpty(prefix))
                    result.Add($"{prefix}={dictOrList?.ToString() ?? ""}");
                else
                    result.Add(true == ConverterHelper.IsNullText((object)dictOrList) ? null : $"{dictOrList?.ToString() ?? ""}");
            }

            return result;
        }
        /// <summary>
        /// Recursively walks a source object (which may be a scalar, collection, or dictionary) and collects all
        /// values that are (or can be converted to) the given target type.
        /// </summary>
        /// <param name="sourceItem">The source value, collection, or dictionary to walk</param>
        /// <param name="targetType">The type that returned items must be, or be convertible to</param>
        /// <returns>A flat sequence of values assignable to (or converted to) targetType</returns>
        private static IEnumerable<object> ConvertToCompatibleItems(object sourceItem, Type targetType)
        {
            var results = new List<object>();

            // a null item is a null item of a target that can hold null, such as the second Item of [{...}, null]
            if (sourceItem == null)
            {
                if (false == targetType.IsValueType || null != Nullable.GetUnderlyingType(targetType))
                    results.Add(null);
                return results;
            }

            // Direct compatibility check
            if (targetType.IsAssignableFrom(sourceItem.GetType()))
            {
                results.Add(sourceItem);
                return results;
            }

            // Handle collections
            if (sourceItem is IEnumerable enumerable && !(sourceItem is string))
            {
                foreach (var nestedItem in enumerable)
                {
                    results.AddRange(ConvertToCompatibleItems(nestedItem, targetType));
                }
                return results;
            }

            // Handle dictionaries
            if (sourceItem is IDictionary dict)
            {
                foreach (var value in dict.Values)
                {
                    if (value != null && targetType.IsAssignableFrom(value.GetType()))
                    {
                        results.Add(value);
                    }
                    else if (value != null)
                    {
                        results.AddRange(ConvertToCompatibleItems(value, targetType));
                    }
                }
                return results;
            }

            // Try type conversion
            var convertedItems = new List<object>();
            var converter = TypeDescriptor.GetConverter(targetType);
            if (converter != null && converter.CanConvertFrom(sourceItem.GetType()))
            {
                try
                {
                    var converted = converter.ConvertFrom(sourceItem);
                    convertedItems.Add(converted);
                }
                catch
                {
                    // Skip items that can't be converted
                }
            }
            else if (targetType == typeof(string))
            {
                try
                {
                    convertedItems.Add(sourceItem.ToString());
                }
                catch
                {
                    // Skip items that can't be converted
                }
            }

            results.AddRange(convertedItems);
            return results;
        }
    }
}
