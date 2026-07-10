using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS.View
{
    public class Manager
    {
        public delegate void Callback();
    }

    public class Controller : MonoBehaviour
    {
        public Canvas Canvas;

        public Transform Animation;

        public virtual string SceneName()
        {
            return string.Empty;
        }

        public virtual void OnActive(object data)
        {
        }

        public virtual void OnShown()
        {
        }

        public virtual void OnHidden()
        {
        }

        public virtual void OnKeyBack()
        {
            ScreenManager.Close();
        }

        protected virtual void Awake()
        {
        }

        protected virtual IEnumerator Start()
        {
            OnActive(null);
            yield return new WaitForSeconds(0.285f);
            OnShown();
        }

        protected virtual void OnDisable()
        {
            OnHidden();
        }
    }
}