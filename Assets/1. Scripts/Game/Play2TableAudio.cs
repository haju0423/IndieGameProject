using UnityEngine;

internal sealed class Play2TableAudio : MonoBehaviour
{
    private AudioSource source, music, showdownMusic;
    private AudioClip chip, card, flip, turn, result, check, fold, caught, missed, shutter, showdownStart;
    private float lastCard = -1, lastFlip = -1, lastCheck = -1, lastFold = -1;

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0;
        source.volume = .55f;
        chip = Resources.Load<AudioClip>("TableAudio/ChipLand");
        card = Resources.Load<AudioClip>("TableAudio/IGC/CardDeal");
        flip = Resources.Load<AudioClip>("TableAudio/IGC/CardFlip");
        turn = Resources.Load<AudioClip>("TableAudio/YourTurn");
        result = Resources.Load<AudioClip>("TableAudio/IGC/Result");
        check = Resources.Load<AudioClip>("TableAudio/CheckTap");
        fold = Resources.Load<AudioClip>("TableAudio/CardFold");
        caught = Resources.Load<AudioClip>("TableAudio/IGC/AccusationSuccess");
        missed = Resources.Load<AudioClip>("TableAudio/IGC/AccusationFail");
        shutter = Resources.Load<AudioClip>("TableAudio/PhotoShutter");

        showdownStart = Resources.Load<AudioClip>("TableAudio/ShowdownStart");
        music = CreateMusicSource("TableAudio/IGC/MountainVillage");
        showdownMusic = CreateMusicSource("TableAudio/ShowdownMusic");
    }

    private float lastChip = -1f;

    internal void ChipLand(float speed)
    {
        // Several chips from one shove can contact the felt on the same physics tick.
        if (speed < .20f || Time.unscaledTime - lastChip < .065f) return;
        lastChip = Time.unscaledTime;
        Play(chip, Mathf.Lerp(.22f, .70f, Mathf.InverseLerp(.20f, 1.65f, speed)));
    }
    internal void YourTurn() => Play(turn, .45f);
    internal void HandEnd() => Play(result, .5f);
    internal void TakePhoto() => Play(shutter, .45f);
    internal void Accusation(bool success) => Play(success ? caught : missed, .5f);

    internal void Check()
    {
        if (Time.unscaledTime - lastCheck < .1f) return;
        lastCheck = Time.unscaledTime;
        Play(check, .4f);
    }

    internal void Fold()
    {
        if (Time.unscaledTime - lastFold < .1f) return;
        lastFold = Time.unscaledTime;
        Play(fold, .5f);
    }

    internal void CardSlide()
    {
        if (Time.unscaledTime - lastCard < .09f) return;
        lastCard = Time.unscaledTime;
        Play(card, .31f);
    }

    internal void CardFlip()
    {
        if (Time.unscaledTime - lastFlip < .10f) return;
        lastFlip = Time.unscaledTime;
        Play(flip, .34f);
    }

    internal void BeginShowdown() => Play(showdownStart, .75f);

    internal void SetMusic(bool village, bool showdown)
    {
        Fade(music, village && !showdown ? .16f : 0f);
        Fade(showdownMusic, showdown ? .28f : 0f);
    }

    private AudioSource CreateMusicSource(string resource)
    {
        var track = gameObject.AddComponent<AudioSource>();
        track.playOnAwake = false;
        track.spatialBlend = 0;
        track.loop = true;
        track.volume = 0f;
        track.clip = Resources.Load<AudioClip>(resource);
        return track;
    }

    private static void Fade(AudioSource track, float volume)
    {
        if (track.clip == null) return;
        if (volume > 0 && !track.isPlaying) track.Play();
        track.volume = Mathf.MoveTowards(track.volume, volume, Time.unscaledDeltaTime * .46f);
        if (volume == 0 && track.volume == 0 && track.isPlaying) track.Stop();
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) source.PlayOneShot(clip, volume);
    }
}
