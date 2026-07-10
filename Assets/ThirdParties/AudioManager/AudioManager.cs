using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using DG.Tweening;

public class AudioManager : Singleton<AudioManager>
{
    public static float DefaultBgmVolume = 1;
    public static float DefaultSfxVolume = 1;
    public static float DefaultVoiceVolume = 1;
    public static float DefaultBgmVolumeScale = 1f;
    public static float DefaultSfxVolumeScale = 1;
    public static float DefaultVoiceVolumeScale = 1;

    static float bgmVolume = -1;
    static float sfxVolume = -1;
    static float voiceVolume = -1;

    static float bgmVolumeScale = 1;

    public static float BgmVolume
    {
        get
        {
            if (bgmVolume != UserSettings.data.BgmVolume)
            {
                bgmVolume = UserSettings.data.BgmVolume;
            }

            return bgmVolume;
        }

        set
        {
            bgmVolume = value;
            instance.m_BgmSource.volume = bgmVolume * DefaultBgmVolumeScale * bgmVolumeScale;
        }
    }

    public static float SfxVolume
    {
        get
        {
            if (sfxVolume != UserSettings.data.SfxVolume)
            {
                sfxVolume = UserSettings.data.SfxVolume;
            }

            return sfxVolume;
        }

        set
        {
            sfxVolume = value;
        }
    }

    public static float VoiceVolume
    {
        get
        {
            if (voiceVolume != UserSettings.data.VoiceVolume)
            {
                voiceVolume = UserSettings.data.VoiceVolume;
            }

            return voiceVolume;
        }

        set
        {
            voiceVolume = value;
        }
    }

    public static void Save()
    {
        PlayerPrefs.SetFloat("BGM_VOLUME", BgmVolume);
        PlayerPrefs.SetFloat("SFX_VOLUME", SfxVolume);
        PlayerPrefs.SetFloat("VOICE_VOLUME", VoiceVolume);
        PlayerPrefs.Save();
    }

    [SerializeField] string m_BgmPath = "Sounds/Bgm";
    [SerializeField] string m_SfxPath = "Sounds/Sfx";
    [SerializeField] string m_VoicePath = "Sounds/Voice";
    [SerializeField] string m_ButtonTapSfx = "sfx_button_tap";
    [SerializeField] AudioSource m_BgmSource;
    [SerializeField] AudioSource m_SfxSource;
    [SerializeField] AudioSource m_VoiceSource;

    Dictionary<string, AudioClip> m_AudioDict = new Dictionary<string, AudioClip>();
    bool m_PauseBgm;
    public AudioSource BGM { get { return m_BgmSource; } }

#if UNITY_IOS && !UNITY_EDITOR
    private static AudioConfiguration _audioConfiguration;
    private static double _lastDspTime;

    void Start()
    {
        _audioConfiguration = AudioSettings.GetConfiguration();
        StartCoroutine(AudioWorkaround());
    }

    IEnumerator AudioWorkaround()
    {
        _lastDspTime = AudioSettings.dspTime;

        while (true)
        {
            yield return new WaitForSeconds(0.03f);

            double dspTime = AudioSettings.dspTime;
            bool isAudioHung = dspTime == _lastDspTime;
            _lastDspTime = dspTime;

            if (isAudioHung)
            {
                Debug.Log("~~~~ Resetting audio");

                var cursor = m_BgmSource.time;
                AudioSettings.Reset(_audioConfiguration);
                m_BgmSource.volume = BgmVolume * DefaultBgmVolumeScale * bgmVolumeScale;
                m_BgmSource.Play();
                m_BgmSource.time = cursor;

                yield return new WaitForSeconds(1f);
            }
        }
    }
#endif

    public string sfxPath
    {
        get { return m_SfxPath; }
    }

    public string bgmPath
    {
        get { return m_BgmPath; }
    }

    public string voicePath
    {
        get { return m_VoicePath; }
    }

    public AudioSource voiceSource
    {
        get { return m_VoiceSource; }
    }

    public void PlayButtonTapSfx()
    {
        PlaySfx(m_ButtonTapSfx);
    }

    public void PlaySfx(string[] array, float volumeScale = 1f)
    {
        if (array.Length > 0)
            PlaySfx(array[UnityEngine.Random.Range(0, array.Length)], volumeScale, true);
    }

    public void PlaySfx(AudioClip[] array, float volumeScale = 1f)
    {
        if (array.Length > 0)
            PlaySfx(array[UnityEngine.Random.Range(0, array.Length)], volumeScale);
    }

    public void PlaySfx(AudioClip audioClip, float volumeScale = 1f)
    {
        m_SfxSource.PlayOneShot(audioClip, SfxVolume * DefaultSfxVolumeScale * volumeScale);
    }

    public void PlaySfx(string audioName, float volumeScale = 1f, bool oneShot = true, bool isLoop = false)
    {
        CacheClip(m_SfxPath, audioName);

        m_SfxSource.volume = SfxVolume * DefaultSfxVolumeScale * volumeScale;
        if (oneShot)
        {
            m_SfxSource.PlayOneShot(m_AudioDict[audioName], m_SfxSource.volume);
        }
        else
        {
            m_SfxSource.loop = isLoop;
            m_SfxSource.clip = m_AudioDict[audioName];
            m_SfxSource.Play();
        }
    }

    public void StopSfx()
    {
        m_SfxSource.Stop();
    }

    public float GetLength(string audioName)
    {
        return (m_AudioDict.ContainsKey(audioName) ? m_AudioDict[audioName].length : 0);
    }

    public float GetSfxLength(string audioName)
    {
        CacheSfx(audioName);
        if (m_AudioDict.TryGetValue(audioName, out AudioClip sfx) && sfx != null)
        {
            return sfx.length;
        }
        return 0;
    }

    public float PlayVoice(AudioClip audioClip, float volumeScale = 1f)
    {
        m_VoiceSource.volume = VoiceVolume * DefaultVoiceVolume * volumeScale;
        m_VoiceSource.PlayOneShot(audioClip, m_VoiceSource.volume);
        return audioClip.length;
    }

    public void PlayVoice(string audioName, float volumeScale = 1f, bool playOneShot = false)
    {
        CacheClip(m_VoicePath, audioName);

        m_VoiceSource.volume = VoiceVolume * DefaultVoiceVolume * volumeScale;
        if (playOneShot)
        {
            m_VoiceSource.PlayOneShot(m_AudioDict[audioName], m_VoiceSource.volume);
        }
        else
        {
            m_VoiceSource.clip = m_AudioDict[audioName];
            m_VoiceSource.Play();
        }
    }

    public void SetVoicePitch(float pitch)
    {
        m_VoiceSource.pitch = pitch;
    }

    public void PlayBgm(string audioName, float volumeScale = 1f)
    {
        CacheBgm(audioName);

        bgmVolumeScale = volumeScale;
        m_BgmSource.volume = BgmVolume * DefaultBgmVolumeScale * bgmVolumeScale;

        bool currentClipNull = (m_BgmSource.clip == null);
        bool sameCurrentClip = (!currentClipNull && m_BgmSource.clip.name == audioName);

        if (sameCurrentClip)
        {
            if (!m_BgmSource.isPlaying)
            {
                m_BgmSource.Play();
            }
        }
        else
        {
            if (!currentClipNull)
            {
                StopBgm();
            }
            m_BgmSource.clip = m_AudioDict[audioName];
            m_BgmSource.Play();
        }
    }

    public void StopBgm(bool clearClip = false)
    {
        if (m_BgmSource.isPlaying)
        {
            m_BgmSource.Stop();
        }

        if (clearClip && m_BgmSource.clip != null)
        {
            Resources.UnloadAsset(m_BgmSource.clip);
            m_BgmSource.clip = null;
        }
    }
    public async void PlayBgmFadeVolume(string audioName, float volumeScale = 1f)
    {
        if (m_tweenBGMFade != null)
        {
            m_tweenBGMFade.Kill();
        }
        CacheBgm(audioName);

        bgmVolumeScale = volumeScale;
        float bgmTarget = BgmVolume * DefaultBgmVolumeScale * bgmVolumeScale;


        bool currentClipNull = (m_BgmSource.clip == null);
        bool sameCurrentClip = (!currentClipNull && m_BgmSource.clip.name == audioName);

        if (sameCurrentClip)
        {
            m_BgmSource.volume = bgmTarget;
            if (!m_BgmSource.isPlaying)
            {
                m_BgmSource.Play();
            }
        }
        else
        {
            if (!currentClipNull)
            {
                await StopBgmFade();
            }
            else
            {
                m_BgmSource.volume = 0;
            }
            m_BgmSource.clip = m_AudioDict[audioName];

            if (bgmTarget != 0)
            {
                _ = m_BgmSource.DOFade(bgmTarget, .5f).SetEase(Ease.InQuart); ;
            }
            m_BgmSource.Play();
        }
    }
    public async UniTask StopBgmFade(bool clearClip = false)
    {
        if (m_tweenBGMFade != null)
        {
            m_tweenBGMFade.Kill();
        }
        if (m_BgmSource.isPlaying)
        {            
            m_BgmSource.DOFade(0, .25f);
            await UniTask.WaitForSeconds(.25f);
            m_BgmSource.Stop();
        }

        if (clearClip && m_BgmSource.clip != null)
        {
            Resources.UnloadAsset(m_BgmSource.clip);
            m_BgmSource.clip = null;
        }
    }
    Tween m_tweenBGMFade;
    public void PauseBGMFade()
    {
        if (m_tweenBGMFade != null)
        {
            m_tweenBGMFade.Kill();
        }
        m_tweenBGMFade = m_BgmSource.DOFade(0, 3f);
    }
    public bool pauseBgm
    {
        set
        {
            m_PauseBgm = value;

            if (m_PauseBgm)
            {
                m_BgmSource.Pause();
            }
            else
            {
                m_BgmSource.UnPause();
            }
        }
    }

    public void CacheClip(AudioClip clip, string audioName)
    {
        if (!m_AudioDict.ContainsKey(audioName))
        {
            m_AudioDict.Add(audioName, clip);
        }
    }

    public void CacheClip(string path, string audioName)
    {
        if (!m_AudioDict.ContainsKey(audioName))
        {
            AudioClip clip = Resources.Load<AudioClip>(System.IO.Path.Combine(path, audioName));
            if (clip == null) { Debug.LogError("audioclip not found " + System.IO.Path.Combine(path, audioName)); }
            m_AudioDict.Add(audioName, clip);
        }
    }

    public void CacheSfx(params string[] array)
    {
        foreach (var item in array)
        {
            CacheSfx(item);
        }
    }

    public void CacheSfx(string audioName)
    {
        CacheClip(m_SfxPath, audioName);
    }

    public void CacheBgm(string audioName)
    {
        CacheClip(m_BgmPath, audioName);
    }

    public void ClearCacheClip(string audioName, bool unloadClip)
    {
        if (m_AudioDict.ContainsKey(audioName))
        {
            if (unloadClip)
            {
                Resources.UnloadAsset(m_AudioDict[audioName]);
            }
            m_AudioDict.Remove(audioName);
        }
    }

    public void ClearCacheClip()
    {
        foreach (var item in m_AudioDict)
        {
            Resources.UnloadAsset(item.Value);
        }
        m_AudioDict.Clear();
    }

    public void UpdateVolume()
    {
        m_BgmSource.volume = BgmVolume * DefaultBgmVolumeScale * bgmVolumeScale;
    }
}