using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grim.Core.Data;

/// <summary>칸과 네모를 숫자 배열로 읽고 쓴다. 칸은 [x, y], 네모는 [x, y, 가로, 세로]다.</summary>
public static class CellConverters
{
    public static readonly IReadOnlyList<JsonConverter> All = [new CellConverter(), new SizeConverter(), new RectConverter()];

    private sealed class CellConverter : JsonConverter<Cell>
    {
        public override Cell Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            Span<int> values = stackalloc int[2];
            ReadNumbers(ref reader, values);
            return new Cell(values[0], values[1]);
        }

        public override void Write(Utf8JsonWriter writer, Cell value, JsonSerializerOptions options) =>
            WriteNumbers(writer, value.X, value.Y);
    }

    private sealed class SizeConverter : JsonConverter<CellSize>
    {
        public override CellSize Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            Span<int> values = stackalloc int[2];
            ReadNumbers(ref reader, values);
            return new CellSize(values[0], values[1]);
        }

        public override void Write(Utf8JsonWriter writer, CellSize value, JsonSerializerOptions options) =>
            WriteNumbers(writer, value.Width, value.Height);
    }

    private sealed class RectConverter : JsonConverter<CellRect>
    {
        public override CellRect Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            Span<int> values = stackalloc int[4];
            ReadNumbers(ref reader, values);
            return new CellRect(values[0], values[1], values[2], values[3]);
        }

        public override void Write(Utf8JsonWriter writer, CellRect value, JsonSerializerOptions options) =>
            WriteNumbers(writer, value.X, value.Y, value.Width, value.Height);
    }

    private static void ReadNumbers(ref Utf8JsonReader reader, scoped Span<int> values)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException($"숫자 {values.Length}개를 [ ]로 묶어 적어야 한다.");
        for (int i = 0; i < values.Length; i++)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out values[i]))
                throw new JsonException($"숫자 {values.Length}개를 [ ]로 묶어 적어야 한다.");
        }
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
            throw new JsonException($"숫자는 {values.Length}개만 적어야 한다.");
    }

    private static void WriteNumbers(Utf8JsonWriter writer, params ReadOnlySpan<int> values)
    {
        writer.WriteStartArray();
        foreach (int value in values)
            writer.WriteNumberValue(value);
        writer.WriteEndArray();
    }
}
