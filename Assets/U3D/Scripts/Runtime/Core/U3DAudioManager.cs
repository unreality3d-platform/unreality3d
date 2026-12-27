using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;
using System.Collections;

public class U3DAudioManager : MonoBehaviour
{
    [Header("AudioMixer")]
    [SerializeField] private AudioMixer mixer;

    [Header("Sliders")]
    [SerializeField] private Slider mainSlider;
    [SerializeField] private Slider ambientSlider;
    [SerializeField] private Slider effectsSlider;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider voiceSlider;

    [Header("Parameters")]
    [SerializeField] private string masterParam = "MasterVolume";
    [SerializeField] private string ambientParam = "AmbientVolume";
    [SerializeField] private string effectsParam = "EffectsVolume";
    [SerializeField] private string musicParam = "MusicVolume";
    [SerializeField] private string voiceParam = "VoiceVolume";

    [Header("WebGL Fallback")]
    [SerializeField] private AudioSource[] mainAudioSources;
    [SerializeField] private AudioSource[] ambientAudioSources;
    [SerializeField] private AudioSource[] effectsAudioSources;
    [SerializeField] private AudioSource[] musicAudioSources;
    [SerializeField] private AudioSource[] voiceAudioSources;
    [SerializeField] private bool useWebGLFallback = true;

    private Coroutine saveCoroutine;
    private bool hasUnsavedChanges;

    private bool UsesFallback => useWebGLFallback && Application.platform == RuntimePlatform.WebGLPlayer;

    /// <summary>
    /// Applies the player's saved volumes to the mixer. Works while this GameObject is inactive,
    /// so U3DSettingsUI can call it at scene start, before the settings panel has been opened.
    /// Call it from Start or later: the mixer discards values set in Awake or OnEnable.
    /// </summary>
    public void ApplySavedVolumes()
    {
        if (mixer == null) return;

        ApplySavedVolume(masterParam, 0);
        ApplySavedVolume(ambientParam, 1);
        ApplySavedVolume(effectsParam, 2);
        ApplySavedVolume(musicParam, 3);
        ApplySavedVolume(voiceParam, 4);
    }

    private void ApplySavedVolume(string parameter, int index)
    {
        if (!PlayerPrefs.HasKey(parameter)) return;
        ApplyVolume(PlayerPrefs.GetFloat(parameter), parameter, index);
    }

    private void Start()
    {
        SetupSlider(mainSlider, masterParam, 0);
        SetupSlider(ambientSlider, ambientParam, 1);
        SetupSlider(effectsSlider, effectsParam, 2);
        SetupSlider(musicSlider, musicParam, 3);
        SetupSlider(voiceSlider, voiceParam, 4);

        if (UsesFallback)
        {
            AutoFindAudioSources();
        }
    }

    private void OnDisable()
    {
        SaveNow();
    }

    private void SetupSlider(Slider slider, string parameter, int index)
    {
        if (slider == null) return;

        slider.minValue = 0.0001f;
        slider.maxValue = 1f;

        float defaultValue = 0.75f;
        if (mixer.GetFloat(parameter, out float currentVolume))
        {
            defaultValue = Mathf.Pow(10f, currentVolume / 20f);
        }

        float savedValue = PlayerPrefs.GetFloat(parameter, defaultValue);
        slider.value = Mathf.Clamp(savedValue, slider.minValue, slider.maxValue);

        ApplyVolume(savedValue, parameter, index);

        slider.onValueChanged.AddListener(value => HandleVolumeChanged(value, parameter, index));
    }

    private void HandleVolumeChanged(float value, string parameter, int index)
    {
        ApplyVolume(value, parameter, index);

        PlayerPrefs.SetFloat(parameter, value);
        hasUnsavedChanges = true;

        if (!isActiveAndEnabled)
        {
            SaveNow();
            return;
        }

        if (saveCoroutine != null)
        {
            StopCoroutine(saveCoroutine);
        }
        saveCoroutine = StartCoroutine(DelayedSave());
    }

    private void ApplyVolume(float sliderValue, string parameter, int audioIndex)
    {
        sliderValue = Mathf.Max(0.0001f, sliderValue);
        float decibelValue = Mathf.Log10(sliderValue) * 20f;

        mixer.SetFloat(parameter, decibelValue);

        if (UsesFallback)
        {
            AudioSource[] sources = GetAudioSourcesForIndex(audioIndex);
            foreach (var source in sources)
            {
                if (source != null)
                {
                    source.volume = sliderValue;
                }
            }
        }
    }

    private AudioSource[] GetAudioSourcesForIndex(int index)
    {
        switch (index)
        {
            case 0: return mainAudioSources ?? new AudioSource[0];
            case 1: return ambientAudioSources ?? new AudioSource[0];
            case 2: return effectsAudioSources ?? new AudioSource[0];
            case 3: return musicAudioSources ?? new AudioSource[0];
            case 4: return voiceAudioSources ?? new AudioSource[0];
            default: return new AudioSource[0];
        }
    }

    private void AutoFindAudioSources()
    {
        if (mainAudioSources == null || mainAudioSources.Length == 0)
        {
            mainAudioSources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        }
    }

    private IEnumerator DelayedSave()
    {
        yield return new WaitForSecondsRealtime(0.5f);
        saveCoroutine = null;
        SaveNow();
    }

    private void SaveNow()
    {
        if (saveCoroutine != null)
        {
            StopCoroutine(saveCoroutine);
            saveCoroutine = null;
        }

        if (!hasUnsavedChanges) return;
        hasUnsavedChanges = false;
        PlayerPrefs.Save();
    }

    private void OnDestroy()
    {
        if (mainSlider != null) mainSlider.onValueChanged.RemoveAllListeners();
        if (ambientSlider != null) ambientSlider.onValueChanged.RemoveAllListeners();
        if (effectsSlider != null) effectsSlider.onValueChanged.RemoveAllListeners();
        if (musicSlider != null) musicSlider.onValueChanged.RemoveAllListeners();
        if (voiceSlider != null) voiceSlider.onValueChanged.RemoveAllListeners();
    }
}