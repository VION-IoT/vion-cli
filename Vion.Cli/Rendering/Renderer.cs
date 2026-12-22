using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spectre.Console;
using Spectre.Console.Rendering;
using Vion.Cli.Commands;
using Vion.Cli.Context;
using Vion.Cli.Derived;
using Vion.Cli.Http;
using Vion.Cli.Infrastructure;

namespace Vion.Cli.Rendering
{
    /// <summary>
    ///     How an answer reaches the user. JSON mode: exactly one document on standard output, the body or an error
    ///     object. Table mode: a list as rows, any other object as key–value pairs, through Spectre; errors and notices on
    ///     standard error. The same two paths for every command, so a rule that holds for one holds for all. An answer
    ///     neither JSON nor text is in neither mode: its bytes go unchanged to standard output. A file `--output` names
    ///     takes any successful answer as it arrived, in place of either mode.
    /// </summary>
    internal static class Renderer
    {
        public const string ReplayedNotice = "replayed: the first answer under this idempotency key.";

        private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

        /// <summary>
        ///     One warning on standard error when the answer to the operation a command invoked says the operation is
        ///     deprecated: in JSON mode and off a terminal too, and never silenced, since whoever runs the call is the one
        ///     who has to move off it before the sunset, and standard output stays the answer. The caller passes only the
        ///     answer to its own request, so a poll or a read made before the request never reaches it.
        /// </summary>
        public static void WriteDeprecation(ApiResponse response, string operation, ApiEnvironment environment, CliServices services)
        {
            if (response.Deprecation == null)
            {
                return;
            }

            var sunset = response.Sunset == null ?
                             null :
                             DateTimeOffset.TryParseExact(response.Sunset, "r", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var date) ?
                                 date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) :
                                 response.Sunset;

            // The link is a reference resolved against the API's URL, so a relative `/changelog` names this
            // environment's changelog. It is printed and never followed, so no origin is checked.
            var changelog = response.DeprecationLink == null ? null :
                            Uri.TryCreate(new Uri(environment.ApiUrl.TrimEnd('/') + "/"), response.DeprecationLink, out var resolved) ? resolved.ToString() :
                            response.DeprecationLink;
            services.Error.WriteLine($"warning: {operation} is deprecated{(sunset != null ? $", sunset {sunset}" : "")}{(changelog != null ? $" — {changelog}" : "")}");
        }

        /// <summary>
        ///     <paramref name="output" /> is `--output`: the file a successful answer is written to as it arrived, or `-` or
        ///     none for standard output.
        /// </summary>
        public static int Render(ApiResponse response, GlobalValues globals, CliServices services, Operation? operation, string? output = null)
        {
            if (response.Replayed)
            {
                services.Error.WriteLine(ReplayedNotice);
            }

            // An answer that still names Operation-Location here was not followed: without --wait the caller learns the
            // flag, with it the wait found no long-running operation in the body — either way the work is named.
            if (response.OperationLocation is { } location)
            {
                services.Error.WriteLine(globals.Wait ?
                                             $"long-running operation at {location} was not followed: its answer is not a long-running operation's. Pick it up with `vion api GET {location} --wait`." :
                                             $"long-running operation at {location}: pass --wait to wait for its outcome, or run `vion api GET {location} --wait`.");
            }

            if (response.IsSuccess)
            {
                if (response.Json is JsonObject envelope && envelope["nextCursor"] is JsonValue cursor && cursor.TryGetValue<string>(out var next) && !string.IsNullOrEmpty(next))
                {
                    services.Error.WriteLine($"next cursor: {next} (pass it as --cursor)");
                }

                // A file takes the answer as it arrived, whatever its media type: a table, a re-indented document or
                // a re-encoded text would each change it. Standard output then holds none of it, under --json too. A
                // waited operation's result arrived inside the operation's body, so it is written as JSON instead.
                if (output is not (null or "-"))
                {
                    File.WriteAllBytes(output, response.Body ?? (response.Json is { } result ? Encoding.UTF8.GetBytes(Json(result)) : []));
                    return ExitCodes.Ok;
                }

                if (response is { IsBinary: true, Body: { } bytes })
                {
                    // A JSON document cannot hold the bytes, and bytes beside it would leave standard output more than
                    // one document, so the answer is refused as the mode's error object.
                    if (globals.Json)
                    {
                        throw new UsageException($"the answer is {response.MediaType}, which --json cannot carry; nothing of it was written. " +
                                                 "Run without --json, with --output <file> or standard output redirected.");
                    }

                    WriteBytes(bytes, response.MediaType, services);
                    return ExitCodes.Ok;
                }

                var body = Fields.Project(response.Json, globals.Fields);
                if (globals.Json)
                {
                    WriteJson(response.Json == null && response.Text != null ? JsonValue.Create(response.Text) : body, services);
                }
                else if (response.Json != null)
                {
                    WriteTable(body, globals, services);
                }
                else if (response.Text != null)
                {
                    services.Out.WriteLine(response.Text);
                }

                return ExitCodes.Ok;
            }

            var error = ApiError.From(response, operation);
            if (globals.Json)
            {
                WriteJson(new JsonObject { ["error"] = error.ToJson() }, services);
            }
            else
            {
                foreach (var line in error.Lines())
                {
                    services.Error.WriteLine(line);
                }
            }

            return ExitCodes.Failure;
        }

        /// <summary>
        ///     The answer with its status and headers, for `api --include`. Table mode puts the status line and the headers
        ///     on standard output before the answer rendered as always; JSON mode writes one document holding all three,
        ///     for a failure too, so that a script reads a refusal's headers as it reads a success's. The exit code follows
        ///     the status either way.
        /// </summary>
        public static int RenderIncluded(ApiResponse response, GlobalValues globals, CliServices services, Operation? operation)
        {
            // Refused before the status line, so that nothing of the answer is written: its bytes cannot follow text
            // headers on standard output, and the JSON document has no place for them.
            if (response is { IsSuccess: true, IsBinary: true })
            {
                throw new UsageException($"--include writes the headers as text with the body, and the answer is {response.MediaType}; nothing of it was written. " +
                                         "Run without --include.");
            }

            if (!globals.Json)
            {
                services.Out.WriteLine($"HTTP {response.Status} {response.Reason}".TrimEnd());
                foreach (var (name, value) in response.Headers)
                {
                    services.Out.WriteLine($"{name}: {value}");
                }

                services.Out.WriteLine();
                return Render(response, globals, services, operation);
            }

            if (response.Replayed)
            {
                services.Error.WriteLine(ReplayedNotice);
            }

            var headers = new JsonObject();
            foreach (var (name, value) in response.Headers)
            {
                headers[name] = value;
            }

            var body = response.Json != null ? Fields.Project(response.Json, globals.Fields) : response.Text != null ? JsonValue.Create(response.Text) : null;
            WriteJson(new JsonObject { ["status"] = response.Status, ["headers"] = headers, ["body"] = body }, services);
            return response.IsSuccess ? ExitCodes.Ok : ExitCodes.Failure;
        }

        public static void WriteJson(JsonNode? node, CliServices services)
        {
            services.Out.WriteLine(Json(node));
        }

        /// <summary>The text <see cref="WriteJson" /> writes, for a caller that renders before it may write.</summary>
        public static string Json(JsonNode? node)
        {
            return node == null ? "null" : node.ToJsonString(Indented);
        }

        public static void WriteTable(JsonNode? node, GlobalValues globals, CliServices services)
        {
            var console = AnsiConsole.Create(new AnsiConsoleSettings
                                             {
                                                 Ansi = AnsiSupport.No,
                                                 ColorSystem = ColorSystemSupport.NoColors,
                                                 Interactive = InteractionSupport.No,
                                                 Out = new StreamOutput(services),
                                             });

            switch (node)
            {
                case JsonObject envelope when envelope["items"] is JsonArray items:
                    console.Write(RowTable(items, globals.Fields));
                    break;
                case JsonObject obj:
                    console.Write(KeyValueTable(obj));
                    break;
                case JsonArray array:
                    console.Write(RowTable(array, globals.Fields));
                    break;
                case null:
                    break;
                default:
                    services.Out.WriteLine(Scalar(node));
                    break;
            }
        }

        /// <summary>A string unquoted, a number or boolean as written, null empty, anything nested as compact JSON.</summary>
        public static string Scalar(JsonNode? value)
        {
            return value switch
            {
                null => "",
                JsonValue scalar when scalar.TryGetValue<string>(out var text) => text,
                _ => value.ToJsonString(),
            };
        }

        /// <summary>
        ///     A binary answer as it arrived, to standard output: whatever the writer holds goes first, so the bytes are never
        ///     interleaved with text.
        /// </summary>
        private static void WriteBytes(byte[] bytes, string? mediaType, CliServices services)
        {
            // A terminal shows the bytes as noise and keeps them in its scrollback, where a bundle's private key does
            // not belong. curl and gzip refuse the same way.
            if (services.Console.IsOutputTerminal)
            {
                throw new UsageException($"the answer is {mediaType}, which is not text, and standard output is a terminal; nothing of it was written. " +
                                         "Pass --output <file>, or redirect standard output to a file or a pipe.");
            }

            services.Out.Flush();
            services.OutStream.Write(bytes);
            services.OutStream.Flush();
        }

        /// <summary>
        ///     The columns are the fields asked for, else every scalar member of any row in first-seen order; `meta` is an
        ///     object and so never one.
        /// </summary>
        private static Table RowTable(JsonArray items, IReadOnlyList<string> fields)
        {
            var columns = new List<string>(fields);
            if (columns.Count == 0)
            {
                foreach (var item in items.OfType<JsonObject>())
                {
                    foreach (var (name, value) in item)
                    {
                        if (value is not JsonObject and not JsonArray && !columns.Contains(name))
                        {
                            columns.Add(name);
                        }
                    }
                }
            }

            var table = new Table { Border = TableBorder.Simple };
            foreach (var column in columns)
            {
                table.AddColumn(new TableColumn(new Text(column)));
            }

            foreach (var item in items)
            {
                table.AddRow(columns.Select(column => (IRenderable)new Text(Scalar(Cell(item, column)))));
            }

            if (columns.Count == 0)
            {
                table.AddColumn(new TableColumn(new Text("(no rows)")));
            }

            return table;
        }

        /// <summary>
        ///     A projected row holds a dotted field under its whole name, as JSON mode prints it; a row that was not projected
        ///     holds it nested. The whole name is looked up first, then the path.
        /// </summary>
        private static JsonNode? Cell(JsonNode? item, string column)
        {
            if (item is JsonObject row && row.TryGetPropertyValue(column, out var projected))
            {
                return projected;
            }

            return Fields.TryGet(item, column, out var nested) ? nested : null;
        }

        private static Table KeyValueTable(JsonObject obj)
        {
            var table = new Table { Border = TableBorder.Simple, ShowHeaders = false };
            table.AddColumn(new TableColumn(new Text("key")));
            table.AddColumn(new TableColumn(new Text("value")));
            foreach (var (name, value) in obj)
            {
                table.AddRow(new Text(name), new Text(Scalar(value)));
            }

            return table;
        }

        /// <summary>
        ///     Spectre's output over the tool's standard output. On a terminal the table fits the window; in a pipe or a
        ///     file it is laid out as if the line were endless, so that a cell — an operationId, a path — is never broken
        ///     across lines for a reader that is a program.
        /// </summary>
        private sealed class StreamOutput : IAnsiConsoleOutput
        {
            private const int Unwrapped = 4000;

            private readonly CliServices _services;

            public StreamOutput(CliServices services)
            {
                _services = services;
            }

            public TextWriter Writer
            {
                get => _services.Out;
            }

            public bool IsTerminal
            {
                get => _services.Console.IsOutputTerminal;
            }

            public int Width
            {
                get => _services.Console.IsOutputTerminal ? _services.Console.OutputWidth : Unwrapped;
            }

            public int Height
            {
                get => 25;
            }

            public void SetEncoding(Encoding encoding)
            {
            }
        }
    }
}