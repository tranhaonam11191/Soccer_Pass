using Newtonsoft.Json;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SettingsData
{
    public float SfxVolume = 1;
    public float BgmVolume = .3f;
    public float VoiceVolume = 1;
    
    public bool IsOnHaptic = true;
    public bool IsOnColorBlind = false;
}
public static class UserSettings
{
    public static SettingsData data;

    static UserSettings()
    {
        Load(); 
    }
    public static void Load()
    {
        var textData = PlayerPrefs.GetString("USER_SETTINGS", string.Empty);
        var changed = false;

        if (!string.IsNullOrEmpty(textData))
        {
            data = JsonConvert.DeserializeObject<SettingsData>(textData);
        }
        else
        {
            data = new SettingsData();
            changed = true;
        }

        if (changed)
        {
            Save();
        }
    }
    public static void Save()
    {
        var textData = JsonConvert.SerializeObject(data);

        PlayerPrefs.SetString("USER_SETTINGS", textData);
        PlayerPrefs.Save();
    }
}
