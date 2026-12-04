using System;
using System.Linq;
using Poker.Application;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The room commits the verdict immediately. Hold the previous presentation until the reveal.
internal sealed class Play2AccusationScene
{
    internal const float CutAt = 2.25f, StageAt = 4.00f, RevealAt = 7.65f, Duration = 10.40f;
    internal const float StageTransitionAt = StageAt - .28f;
    private static readonly Color Cream = Play2UGui.Hex("FFF0D1");
    private static readonly Color Amber = Play2UGui.Hex("F0CA83");
    private static readonly Color Red = Play2UGui.Hex("B74432");
    private static readonly Color Ink = Play2UGui.Hex("130F13");
    private readonly RectTransform overlay, graphic, seal;
    private readonly CanvasGroup letterbox, graphicFade;
    private readonly Image shade;
    private readonly TMP_Text pairing, caption, detail;
    private readonly RawImage accuserFace, targetFace;
    private HoldemRoomPacket confirmed;
    private HoldemTurnAccusationPacket shownVerdict;
    private float started;

    internal bool Playing => confirmed != null;
    internal float Age => Time.unscaledTime - started;
    internal float FinishAt => started + Duration;
    internal int Accuser => confirmed?.turnAccusation.accuser ?? 0;
    internal int Target => confirmed?.turnAccusation.target ?? 0;
    internal bool IsStage => Playing && Age >= StageTransitionAt;
    internal bool ResultVisible => Playing && Age >= RevealAt;

    internal Play2AccusationScene(RectTransform canvas, TMP_FontAsset font)
    {
        overlay = Play2UGui.Fill("Accusation cinematic", canvas);
        shade = Play2UGui.Image(overlay, Color.clear, true);
        letterbox = Play2UGui.Fill("Stage curtains", overlay).gameObject.AddComponent<CanvasGroup>();
        MakeBar((RectTransform)letterbox.transform, true);
        MakeBar((RectTransform)letterbox.transform, false);

        graphic = Play2UGui.Fill("Accusation illustration", overlay);
        graphicFade = graphic.gameObject.AddComponent<CanvasGroup>();
        Play2UGui.Image(graphic, Play2UGui.Hex("281917"));
        var sash = Play2UGui.Rect("Diagonal slash", graphic, Vector2.zero, new Vector2(2200, 166));
        sash.localEulerAngles = new Vector3(0, 0, -8);
        Play2UGui.Image(sash, Red);
        Play2UGui.Panel("Gold edge", sash, new Vector2(0, 84), new Vector2(2200, 4), Amber);
        Play2UGui.Panel("Gold edge", sash, new Vector2(0, -84), new Vector2(2200, 4), Amber);
        accuserFace = MakeFace(graphic, -.19f, -8);
        targetFace = MakeFace(graphic, .19f, 8);

        var stage = Play2UGui.Rect("Verdict typography", overlay, Vector2.zero, Vector2.zero);
        stage.anchorMin = stage.anchorMax = new Vector2(.5f, .5f);
        seal = Play2UGui.Rect("Stamp", stage, Vector2.zero, new Vector2(506, 108));
        caption = Play2UGui.Text("Call", seal, "", Vector2.zero, seal.sizeDelta, 70, Cream, font, style: FontStyles.Bold);
        Play2HudArt.Fit((TextMeshProUGUI)caption, 36);
        pairing = Play2UGui.Text("Players", stage, "", new Vector2(0, -75), new Vector2(460, 33), 21, Amber,
            font, style: FontStyles.Bold);
        detail = Play2UGui.Text("Outcome detail", stage, "", new Vector2(0, -110), new Vector2(500, 32), 20, Cream, font);
        pairing.richText = detail.richText = false;
        Play2HudArt.Fit((TextMeshProUGUI)pairing, 14);
        Play2HudArt.Fit((TextMeshProUGUI)detail, 14);
        overlay.gameObject.SetActive(false);
    }

    private static void MakeBar(RectTransform parent, bool top)
    {
        var bar = Play2UGui.Panel(top ? "Top bar" : "Bottom bar", parent, Vector2.zero, Vector2.zero, Ink);
        bar.anchorMin = top ? Vector2.up : Vector2.zero;
        bar.anchorMax = top ? Vector2.one : Vector2.right;
        bar.offsetMin = top ? new Vector2(0, -62) : Vector2.zero;
        bar.offsetMax = top ? Vector2.zero : new Vector2(0, 62);
    }

    private static RawImage MakeFace(RectTransform parent, float fromCenter, float angle)
    {
        var frame = Play2HudArt.Plate("Character illustration", parent, new Vector2(0, 3), new Vector2(170, 170), "MarketPanel");
        frame.GetComponent<Image>().color = Ink;
        frame.anchorMin = frame.anchorMax = new Vector2(.5f + fromCenter, .5f);
        frame.localEulerAngles = new Vector3(0, 0, angle);
        var face = Play2UGui.Rect("Face", frame, Vector2.zero, new Vector2(156, 156)).gameObject.AddComponent<RawImage>();
        face.raycastTarget = false;
        return face;
    }

    internal bool Shows(HoldemTurnAccusationPacket verdict) => SameVerdict(shownVerdict, verdict);

    internal HoldemRoomPacket Present(HoldemRoomPacket current, HoldemRoomPacket incoming, Action<int, int> onCall)
    {
        bool sameHand = current?.hasGame == true && incoming?.hasGame == true
            && current.sessionId == incoming.sessionId && current.viewerSeat == incoming.viewerSeat
            && current.game.handId == incoming.game.handId;
        if (!sameHand)
        {
            Clear();
            shownVerdict = null;
            return incoming;
        }
        if (Playing && Age >= Duration) Clear();
        var verdict = incoming.hasTurnAccusation ? incoming.turnAccusation : null;
        if (!Playing && !incoming.paused && verdict != null && verdict.handId == current.game.handId && !Shows(verdict)
            && !SameVerdict(current.hasTurnAccusation ? current.turnAccusation : null, verdict))
        {
            confirmed = incoming;
            shownVerdict = verdict;
            started = Time.unscaledTime;
            Play2HudArt.SetSeatPortrait(accuserFace, verdict.accuser);
            Play2HudArt.SetSeatPortrait(targetFace, verdict.target);
            pairing.text = $"{Name(incoming, verdict.accuser)}  →  {Name(incoming, verdict.target)}";
            int folded = verdict.caught ? verdict.target : verdict.accuser;
            string outcome = $"{Name(incoming, folded)} 폴드";
            var fine = incoming.history?.entries?.LastOrDefault(entry => entry.kind == (int)HoldemHistoryKind.AccusationFine
                && entry.seat == folded && entry.street == verdict.street);
            if (!verdict.caught && fine?.amount > 0) outcome += $"   벌금 {fine.amount}칩";
            detail.text = outcome;
            overlay.gameObject.SetActive(true);
            overlay.SetAsLastSibling();
            onCall(verdict.accuser, verdict.target);
        }
        if (!Playing) return incoming;
        Draw();
        return ResultVisible ? confirmed : current;
    }

    private void Draw()
    {
        float age = Age;
        bool cut = age >= CutAt && age < StageAt;
        bool first = age < CutAt;
        bool result = ResultVisible;
        letterbox.alpha = Mathf.Min(Mathf.Clamp01(age / .25f), Mathf.Clamp01((Duration - age) / .42f));
        graphic.gameObject.SetActive(cut);
        graphicFade.alpha = cut ? Mathf.Min(Mathf.Clamp01((age - CutAt) / .13f), Mathf.Clamp01((StageAt - age) / .28f)) : 0;
        shade.color = new Color(.04f, .018f, .025f,
            first ? Mathf.Lerp(.40f, .08f, Mathf.Clamp01(age / .42f)) : cut ? .44f : .12f * letterbox.alpha);
        if (cut)
        {
            float flyIn = Mathf.SmoothStep(0, 1, (age - CutAt) / .54f);
            var caller = (RectTransform)accuserFace.transform.parent;
            var opponent = (RectTransform)targetFace.transform.parent;
            caller.anchoredPosition = new Vector2(-125 * (1 - flyIn), 3);
            opponent.anchoredPosition = new Vector2(125 * (1 - flyIn), -4);
            caller.localScale = Vector3.one * Mathf.Lerp(.86f, 1.10f, flyIn);
            opponent.localScale = Vector3.one * Mathf.Lerp(.86f, 1.03f, flyIn);
        }
        seal.gameObject.SetActive(!first);
        pairing.gameObject.SetActive(!first);
        detail.gameObject.SetActive(result);

        seal.anchoredPosition = new Vector2(0, cut ? 0 : -200);
        pairing.rectTransform.anchoredPosition = new Vector2(0, cut ? -126 : -241);
        detail.rectTransform.anchoredPosition = new Vector2(0, -269);
        seal.localEulerAngles = new Vector3(0, 0, cut ? -7 : 0);
        float impactAge = cut ? age - CutAt : age - RevealAt;
        seal.localScale = Vector3.one * (cut || result ? Mathf.Lerp(1.20f, 1f, Mathf.Clamp01(impactAge / .22f)) : .63f);
        caption.text = cut ? "고발!" : result ? (shownVerdict.caught ? "고발 적중" : "고발 실패") : "과연 고발이 맞았을까?";
        caption.color = result ? (shownVerdict.caught ? Amber : Play2UGui.Hex("FFC1A7")) : Cream;
    }

    private void Clear()
    {
        confirmed = null;
        overlay.gameObject.SetActive(false);
    }

    private static bool SameVerdict(HoldemTurnAccusationPacket a, HoldemTurnAccusationPacket b) =>
        a != null && b != null && a.handId == b.handId && a.street == b.street && a.accuser == b.accuser && a.target == b.target;

    private static string Name(HoldemRoomPacket packet, int seat) =>
        packet.members.FirstOrDefault(member => member.seat == seat)?.name ?? $"{seat}번";
}
