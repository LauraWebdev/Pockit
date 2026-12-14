using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Pockit.Core.Json;

/// <summary>JSON options for the Pocket's files and the openFPGA library</summary>
public static class PocketJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,

        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions DocumentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Reads and parses a JSON file</summary>
    /// <returns>The value, or <see langword="null"/> when the file doesn't exist</returns>
    /// <exception cref="InvalidDataException">The file isn't valid JSON or doesn't match <typeparamref name="T"/></exception>
    /// <exception cref="IOException">The file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be read</exception>
    public static async Task<T?> ReadFileAsync<T>(string path, CancellationToken cancellationToken = default) where T : class
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, Options, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{path} is not valid: {e.Message}", e);
        }
    }

    /// <summary>Reads a JSON file as nodes</summary>
    /// <returns>The root, or <see langword="null"/> when the file doesn't exist</returns>
    /// <exception cref="InvalidDataException">The file isn't valid JSON</exception>
    /// <exception cref="IOException">The file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be read</exception>
    public static async Task<JsonNode?> ReadNodeAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonNode.ParseAsync(stream, documentOptions: DocumentOptions, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{path} is not valid: {e.Message}", e);
        }
    }

    /// <summary>Writes <paramref name="value"/> as JSON</summary>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    public static async Task WriteFileAsync<T>(string path, T value, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Write to temp file in case it gets corrupted
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, value, Options, cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}

/// <summary>Reads a number in the Analogue Pocket format</summary>
public sealed class PocketNumberConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Number => reader.TryGetInt64(out var number) ? number : (long)reader.GetDouble(),
            JsonTokenType.String => TryParse(reader.GetString(), out var number) ? number : throw new JsonException($"'{reader.GetString()}' is not a number."),
            JsonTokenType.True => 1,
            JsonTokenType.False => 0,
            _ => throw new JsonException($"Expected a number, got {reader.TokenType}."),
        };
    }

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options) => writer.WriteNumberValue(value);

    /// <summary>Parses decimal or <c>0x</c> hex text</summary>
    public static bool TryParse(string? text, out long value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = text.Trim();
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)
            : long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}

/// <summary>A <see cref="PocketNumberConverter"/> for optional numbers</summary>
public sealed class NullablePocketNumberConverter : JsonConverter<long?>
{
    private static readonly PocketNumberConverter Inner = new();

    public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.Null ? null : Inner.Read(ref reader, typeof(long), options);
    }

    public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
    {
        if (value is { } number)
        {
            writer.WriteNumberValue(number);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
