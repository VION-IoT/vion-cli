using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vion.Cli.Commands;
using Vion.Cli.Derived;
using Vion.Cli.Infrastructure;

namespace Vion.Cli.Http
{
    /// <summary>
    ///     The body of a call from what the user gave: `--input` as the document, `-f` pairs as strings, `-F` pairs typed,
    ///     in command-line order, dotted keys nesting and a key ending in `[]` appending to a list — `gh api`'s shape. A
    ///     multipart body is the file part from `--file` and the text parts from
    ///     `-f` and `-F`, `-F` untyped since a part is text.
    /// </summary>
    internal static class BodyInput
    {
        public static JsonNode? BuildJson(BodyValues body, CliServices services)
        {
            if (!body.Any)
            {
                return null;
            }

            JsonNode? document = null;
            if (body.Input != null)
            {
                var text = body.Input == "-" ? services.In.ReadToEnd() : ReadFile("--input", body.Input);
                try
                {
                    document = JsonNode.Parse(text);
                }
                catch (JsonException exception)
                {
                    throw new UsageException($"--input: not JSON: {exception.Message}");
                }
            }

            if (body.Pairs.Count == 0)
            {
                return document;
            }

            var members = body.Pairs.Select(Member).ToList();
            var both = members.GroupBy(m => m.Path).FirstOrDefault(g => g.Any(m => m.List) && g.Any(m => !m.List));
            if (both != null)
            {
                throw new UsageException($"'{both.Key}' is given both as a list, with [], and as one value; pass one of them.");
            }

            // A list's name used as an object too, by a dotted key through it, in either order: neither reading wins.
            var lists = members.Where(m => m.List).Select(m => m.Path).ToHashSet(StringComparer.Ordinal);
            var through = members.Select(m => (Member: m, List: lists.FirstOrDefault(l => m.Path.StartsWith(l + ".", StringComparison.Ordinal))))
                                 .FirstOrDefault(t => t.List != null);
            if (through.List != null)
            {
                throw new UsageException($"'{through.List}' is given both as a list, with [], and as an object, by '{through.Member.Pair.Text}'; pass one of them.");
            }

            if (document == null)
            {
                document = new JsonObject();
            }

            if (document is not JsonObject target)
            {
                throw new UsageException("-f and -F set members of an object, and --input gave something else.");
            }

            var started = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in members)
            {
                var value = member.Pair.Typed ? Typed(member.Value, services) : JsonValue.Create(member.Value);
                Set(target, member, value, started);
            }

            return target;
        }

        public static HttpContent JsonContent(JsonNode node)
        {
            return new StringContent(node.ToJsonString(), new UTF8Encoding(false), "application/json");
        }

        public static HttpContent BuildMultipart(Body body, BodyValues values, CliServices services)
        {
            if (values.File == null)
            {
                throw new UsageException($"this operation uploads a file: pass --file <path> as its '{body.FilePart}' part.");
            }

            if (!File.Exists(values.File))
            {
                throw new UsageException($"--file: '{values.File}' does not exist.");
            }

            // The parts are owned by the multipart content, which the request owns and disposes with itself.
#pragma warning disable CA2000
            var content = new MultipartFormDataContent();
            var fileContent = new StreamContent(File.OpenRead(values.File));
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Add(fileContent, body.FilePart ?? "file", Path.GetFileName(values.File));
            foreach (var pair in values.RawFields)
            {
                var (key, value) = SplitPair(pair);
                content.Add(new StringContent(value, new UTF8Encoding(false)), key);
            }

            foreach (var pair in values.Fields)
            {
                var (key, value) = SplitPair(pair);
                var text = value.StartsWith('@') ? Referenced(value, services) : value;
                content.Add(new StringContent(text, new UTF8Encoding(false)), key);
            }
#pragma warning restore CA2000

            return content;
        }

        public static KeyValuePair<string, string> SplitPair(string pair)
        {
            var at = pair.IndexOf('=', StringComparison.Ordinal);
            if (at <= 0)
            {
                throw new UsageException($"'{pair}' is not key=value.");
            }

            return new KeyValuePair<string, string>(pair[..at], pair[(at + 1)..]);
        }

        /// <summary>A file the user named that is not there is a usage error naming it, not a stack trace.</summary>
        private static string ReadFile(string option, string path)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                throw new UsageException($"{option}: '{path}' does not exist.");
            }
        }

        /// <summary>`-F`'s `@` value: `@-` standard input, `@file` the file's text.</summary>
        private static string Referenced(string value, CliServices services)
        {
            var path = value[1..];
            return path == "-" ? services.In.ReadToEnd() : ReadFile("-F", path);
        }

        /// <summary>
        ///     `-F`'s typing: the JSON literals and numbers as themselves, `@file` as the file's text, everything else a
        ///     string.
        /// </summary>
        private static JsonValue? Typed(string value, CliServices services)
        {
            switch (value)
            {
                case "true":
                    return JsonValue.Create(true);
                case "false":
                    return JsonValue.Create(false);
                case "null":
                    return null;
                default:
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                    {
                        return JsonValue.Create(integer);
                    }

                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    {
                        return JsonValue.Create(number);
                    }

                    if (value.StartsWith('@'))
                    {
                        return JsonValue.Create(Referenced(value, services));
                    }

                    return JsonValue.Create(value);
            }
        }

        /// <summary>
        ///     A pair of a JSON body read: the dotted path it sets, and whether its key ends in `[]`, appending to the list
        ///     there. `[]` anywhere else is refused: a list of objects is a document.
        /// </summary>
        private static JsonMember Member(BodyPair pair)
        {
            var (key, value) = SplitPair(pair.Text);
            var list = key.EndsWith("[]", StringComparison.Ordinal);
            var path = list ? key[..^2] : key;
            if (path.Length == 0)
            {
                throw new UsageException($"'{pair.Text}' is not key=value.");
            }

            if (path.Contains("[]", StringComparison.Ordinal))
            {
                throw new UsageException($"'{pair.Text}': [] appends to a list only at the end of a key; give a list of objects as a document with --input.");
            }

            return new JsonMember(pair, path, list, value);
        }

        /// <summary>
        ///     A dotted key creates the objects on the way; an existing member of another shape is replaced. A list key's
        ///     first pair replaces the member with a new list, and each next one appends to it.
        /// </summary>
        private static void Set(JsonObject target, JsonMember member, JsonNode? value, HashSet<string> started)
        {
            var segments = member.Path.Split('.');
            var current = target;
            foreach (var segment in segments.Take(segments.Length - 1))
            {
                if (current[segment] is not JsonObject next)
                {
                    next = new JsonObject();
                    current[segment] = next;
                }

                current = next;
            }

            if (!member.List)
            {
                current[segments[^1]] = value;
                return;
            }

            if (!started.Add(member.Path) && current[segments[^1]] is JsonArray list)
            {
                list.Add(value);
                return;
            }

            current[segments[^1]] = new JsonArray(value);
        }

        private sealed record JsonMember(BodyPair Pair, string Path, bool List, string Value);
    }
}