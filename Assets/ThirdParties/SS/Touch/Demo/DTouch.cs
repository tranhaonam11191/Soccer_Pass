using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using SS.Touch;

public class DTouch : MonoBehaviour
{
    [SerializeField] Transform m_Cube;

    Vector3 m_CurrentMousePosition;

    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            m_CurrentMousePosition = Input.mousePosition;
        }
        else if (Input.GetMouseButton(0))
        {
            m_Cube.RotateByDragging(m_CurrentMousePosition, Input.mousePosition, Camera.main);

            m_CurrentMousePosition = Input.mousePosition;
        }
    }
}