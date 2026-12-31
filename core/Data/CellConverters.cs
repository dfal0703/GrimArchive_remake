using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grim.Core.Data;

/// <summary>칸과 네모를 숫자 배열로 읽고 쓴다. 칸은 [x, y], 네모는 [x, y, 가로, 세로]다.</summary>
public static class CellConverters
{
    public static readonly IReadOnlyList<JsonConverter> All =
    [
        new NumbersConverter<Cell>(2, n => new Cell(n[0], n[1]), c => [c.X, c.Y]),
        new NumbersConverter<CellSize>(2, n => new CellSize(n[0], n[1]), s => [s.Width, s.Height]),
        new NumbersConverter<CellRect>(4, n => new CellRect(n[0], n[1], n[2], n[3]), r => [r.X, r.Y, r.Width, r.Height]),
    ];

    /// <summary>정해진 수의 정수 배열로 적는 값.</summary>
    private sealed class NumbersConverter<T>(int count, Func<int[], T> join, Func<T, int[]> split) : JsonConverter<T>
    {
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException($"숫자 {count}개를 [ ]로 묶어 적어야 한다.");
            var numbers = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out numbers[i]))
                    throw new JsonException($"숫자 {count}개를 [ ]로 묶어 적어야 한다.");
            }
            if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
                throw new JsonException($"숫자는 {count}개만 적어야 한다.");
            return join(numbers);
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (int number in split(value))
                writer.WriteNumberValue(number);
            writer.WriteEndArray();
        }
    }
}
