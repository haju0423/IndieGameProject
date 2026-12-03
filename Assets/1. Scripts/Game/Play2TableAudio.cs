using UnityEngine;

internal sealed class Play2TableAudio : MonoBehaviour
{
    private AudioSource source, music;
    private AudioClip chip, card, flip, turn, result, check, fold, caught, missed, shutter;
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

        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0;
        music.loop = true;
        music.volume = 0f;
        music.clip = Resources.Load<AudioClip>("TableAudio/IGC/MountainVillage");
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

    internal void SetVillageMusic(bool audible)
    {
        if (music.clip == null) return;
        if (audible && !music.isPlaying) music.Play();
        music.volume = Mathf.MoveTowards(music.volume, audible ? .16f : 0f, Time.unscaledDeltaTime * .32f);
        if (!audible && music.volume <= 0f && music.isPlaying) music.Stop();
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) source.PlayOneShot(clip, volume);
    }
}
