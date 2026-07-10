using Newtonsoft.Json;
using System;
using UnityEngine;

public partial class UserData
{
    public bool IsTutorial1Complete;       

    int _money = 0;

    [JsonProperty]
    public int money
    {
        get
        {
            return _money;
        }
        protected set
        {
            _money = value;
            //RefreshableCurrency.RefreshAll();
        }
    }

    public void CoinTransaction(int amount, bool playSfx = true)
    {
        if (amount < 0 && playSfx)
        {
            AudioManager.instance.PlaySfx("sfx_use_coin");
        }
        money += amount;
    }

    public void CoinTransaction(int amount, string source, string sourceCategory, bool refreshAll = true)
    {
        if (amount < 0)
        {
            AudioManager.instance.PlaySfx("sfx_use_coin");
        }

        if (refreshAll)
        {
            money += amount;
        }
        else
        {
            _money += amount;
        }        
    }

    public bool Init()
    {
        bool changed = false;

        return changed;
    }
}

public static partial class User
{
    public static UserData data;    

    public static void Load()
    {
        var textData = PlayerPrefs.GetString("USER_DATA", string.Empty);
        var changed = false;

        if (!string.IsNullOrEmpty(textData))
        {
            data = JsonConvert.DeserializeObject<UserData>(textData);
        }
        else
        {
            data = new UserData();
            changed = true;
        }

        if (data.Init())
        {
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
        PlayerPrefs.SetString("USER_DATA", textData);
        PlayerPrefs.Save();
    }
}
