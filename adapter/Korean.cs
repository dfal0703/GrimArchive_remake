namespace Grim.Adapter;

/// <summary>이름 뒤에 붙는 조사를 고른다.</summary>
internal static class Korean
{
    /// <param name="closed">받침이 있을 때</param>
    /// <param name="open">받침이 없을 때</param>
    public static string With(string word, string closed, string open) => word + (EndsClosed(word) ? closed : open);

    private static bool EndsClosed(string word)
    {
        char last = word.Length > 0 ? word[^1] : ' ';
        // 한글 음절은 28개마다 받침 없는 글자로 시작한다.
        return last is >= '가' and <= '힣' ? (last - '가') % 28 != 0 : char.IsAsciiDigit(last) && last is '0' or '1' or '3' or '6' or '7' or '8';
    }
}
