using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ToggleAudio : MonoBehaviour
{
    void Awake()
    {
        GetComponent<Toggle>().onValueChanged.AddListener(Play);
    }

    void Play(bool isActive)
    {
        if (AudioManager.instance != null && isActive)
        {
            AudioManager.instance.PlayButtonTapSfx();
        }
    }
}
