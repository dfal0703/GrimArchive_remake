using Grim.Core;

namespace Grim.Adapter.View;

/// <summary>말투. 말풍선의 색을 정한다.</summary>
internal enum SpeechTone
{
    Calm,
    Alert,
    Fear,
    Panic,
}

/// <param name="Rank">같은 유닛이 다른 말을 하고 있을 때 밀어낼 수 있는 순위</param>
/// <param name="IsCommand">리더가 파티에 내리는 명령인지</param>
/// <param name="Lines">이 가운데 하나를 고른다. {이}, {을}은 이름에 조사를 붙인 것이고 {}는 이름만이다</param>
internal sealed record SpeechLine(SpeechTone Tone, int Rank, bool IsCommand, params string[] Lines)
{
    public string Pick(Random random, string? subject)
    {
        // 이름이 없으면 이름이 들어가는 문장은 고르지 않는다.
        var able = subject is null ? [.. Lines.Where(l => !l.Contains('{'))] : Lines;
        string line = able.Length > 0 ? able[random.Next(able.Length)] : "";
        return subject is null ? line : line
            .Replace("{이}", Korean.With(subject, "이", "가"))
            .Replace("{을}", Korean.With(subject, "을", "를"))
            .Replace("{이다}", Korean.With(subject, "이다", "다"))
            .Replace("{}", subject);
    }
}

/// <summary>
/// 상황마다의 대사. 리더의 명령, 본인의 변화, 그리고 소리·적 발견·조사·줍기에 대한 반응만 말한다.
/// 하는 일을 일일이 설명하는 말은 넣지 않는다. 화면이 말풍선으로 뒤덮이면 정작 중요한 말을 놓친다.
/// </summary>
internal static class SpeechLines
{
    private static SpeechLine Order(SpeechTone tone, int rank, params string[] lines) => new(tone, rank, true, lines);

    private static SpeechLine Own(SpeechTone tone, int rank, params string[] lines) => new(tone, rank, false, lines);

    private static readonly Dictionary<SpeechTopic, SpeechLine> All = new()
    {
        [SpeechTopic.Gather] = Order(SpeechTone.Calm, 60, "모여! 정비한다.", "전원 집결! 대열을 갖춰라."),
        [SpeechTopic.Advance] = Order(SpeechTone.Alert, 60, "이동한다! 전원 문 앞에 모여라!", "다음 방으로 간다. 대열을 갖춰라!"),
        [SpeechTopic.BreakDoor] = Order(SpeechTone.Alert, 60, "문을 부숴라!", "돌파한다! 문부터 열어!", "막힌 문이다. 전원 공격!"),
        [SpeechTopic.EnterRoom] = Order(SpeechTone.Alert, 60, "진입한다! 앞에서부터 차례로!", "한 명씩 들어간다! 대열을 유지해라!"),
        [SpeechTopic.Search] = Order(SpeechTone.Calm, 60, "흩어져서 수색한다!", "각자 방을 살펴라!"),
        [SpeechTopic.StrikeCore] = Order(SpeechTone.Alert, 70, "코어를 부숴라!", "저게 코어다! 전원 공격!"),
        [SpeechTopic.CoreFound] = Order(SpeechTone.Alert, 65, "코어를 찾았다!", "이게 던전의 코어인가…"),
        [SpeechTopic.Withdraw] = Order(SpeechTone.Alert, 80, "더는 버틸 수 없다… 후퇴한다!", "전원 물러서! 일단 살아야 해!"),
        [SpeechTopic.GoHome] = Order(SpeechTone.Calm, 60, "임무는 끝났다. 돌아가자.", "할 일은 다 했어. 철수한다."),
        [SpeechTopic.Rest] = Order(SpeechTone.Calm, 60, "잠깐 숨을 돌리자.", "상처부터 돌봐라. 쉬었다 간다."),
        [SpeechTopic.SetForth] = Order(SpeechTone.Alert, 60, "침공을 개시한다! 던전으로 진입!", "가자! 이 던전을 정복한다!"),

        // 원본 게임의 대사
        [SpeechTopic.FocusFire] = Order(SpeechTone.Alert, 72, "{을} 집중 공격하라!", "전원 {을} 노려라!", "{} 하나만 노려라! 집중 공격!"),
        [SpeechTopic.StrikeHard] = Order(SpeechTone.Alert, 72, "지금이다! 강하게 쳐라!", "한 방에 끝내자! 강공격!"),
        [SpeechTopic.Suppress] = Order(SpeechTone.Alert, 72, "{을} 제압하라!", "{}의 발을 묶어라!", "{}부터 묶어라! 제압!"),
        [SpeechTopic.Protect] = Order(SpeechTone.Alert, 72, "{을} 보호하라!", "{이} 위험하다! 지켜라!", "{} 곁을 지켜라!"),
        [SpeechTopic.ProtectMe] = Order(SpeechTone.Alert, 72, "내가 위험하다! 나를 지켜라!", "나부터 지켜라! 위험하다!"),

        [SpeechTopic.Panicked] = Own(SpeechTone.Panic, 85, "으아아아악!", "더는 안 돼…!", "몸이 움직이지 않아…"),
        [SpeechTopic.Fled] = Own(SpeechTone.Panic, 90, "난 살아남을거야!!!!", "흐아아악", "더는 못 싸워!!"),
        [SpeechTopic.LeaderLost] = Own(SpeechTone.Panic, 82, "리더가 죽었다!", "리더가 쓰러졌어!"),
        [SpeechTopic.Promoted] = Order(SpeechTone.Alert, 81, "내가 지휘한다!"),
        [SpeechTopic.AllyLost] = Own(SpeechTone.Fear, 55, "동료가 죽었어..", "동료가 죽었어! 안 돼…"),

        [SpeechTopic.HeardNoise] = Own(SpeechTone.Calm, 20, "방금 무슨 소리지?", "저쪽에서 소리가 났어."),
        [SpeechTopic.EnemySpotted] = Own(SpeechTone.Alert, 50, "적이다!!!"),
        [SpeechTopic.TrapSpotted] = Own(SpeechTone.Alert, 45, "함정이다! 밟지 마!", "바닥 조심해. 함정이 있어."),
        [SpeechTopic.TrapRemembered] = Own(SpeechTone.Calm, 46, "여기 함정이 있다고 했어. 조심해.", "보고받은 그 함정이다. 밟지 마."),
        [SpeechTopic.TrapTaken] = Own(SpeechTone.Calm, 46, "그 함정, 내가 풀게.", "건드리지 마. 내가 갈게."),
        [SpeechTopic.WayRemembered] = Own(SpeechTone.Calm, 46, "지난번 지도대로야. 이쪽이다.", "보고받은 길이 맞아. 헤맬 것 없어."),
        [SpeechTopic.KindRemembered] = Own(SpeechTone.Alert, 47, "{이다}! 상대하는 법은 들었어.", "{이다}. 이번엔 준비해 왔다!"),
        [SpeechTopic.Investigate] = Own(SpeechTone.Calm, 25, "저건 뭐지? 조사해 보자.", "수상한 물건이 있다."),
        [SpeechTopic.PickUp] = Own(SpeechTone.Calm, 25, "이건 챙겨가야지.", "쓸 만한 물건이군!"),
        [SpeechTopic.FoundTarget] = Own(SpeechTone.Alert, 48, "목표 찾았다!", "저게 우리 목표다."),
    };

    public static SpeechLine Of(SpeechTopic topic) => All[topic];
}
