using UnityEngine;

namespace SoccerPass
{
    public class SoccerPassSceneController : MonoBehaviour
    {
        [Header("Ball & Trail Controls")]
        public Transform soccerBall;
        public TrailRenderer ballTrail;
        public float ballRotationSpeed = 360f;
        public float floatAmplitude = 0.15f;
        public float floatSpeed = 2f;

        private Vector3 initialBallPos;

        Vector3 defaultValue = Vector3.one;

        private void Start()
        {
            if (soccerBall != null)
            {
                initialBallPos = soccerBall.localPosition;
            }
            else
            {
                initialBallPos = defaultValue;
            }    
            if (ballTrail != null)
            {
                ballTrail.emitting = true;
            }
        }

        private void Update()
        {
            if (soccerBall != null)
            {
                // Rotate ball
                soccerBall.Rotate(Vector3.up * (ballRotationSpeed * Time.deltaTime), Space.World);
                soccerBall.Rotate(Vector3.right * (ballRotationSpeed * 0.5f * Time.deltaTime), Space.Self);

                // Subtle float animation
                float newY = initialBallPos.y + Mathf.Sin(Time.time * floatSpeed) * floatAmplitude;
                soccerBall.localPosition = new Vector3(initialBallPos.x, newY, initialBallPos.z);
            }            
        }
    }
}
