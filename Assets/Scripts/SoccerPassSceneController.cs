using UnityEngine;

namespace SoccerPass
{
    public class SoccerPassSceneController : MonoBehaviour
    {
        [Header("Ball & Trail Controls")]
        public Transform soccerBall;
        public TrailRenderer ballTrail;
        public float BallRotationSpeed = 360f;
        public float FloatAmplitude = 0.15f;
        public float FloatSpeed = 2f;

        private Vector3 _initialBallPos;

        Vector3 DefaultValue = Vector3.one;

        private void Start()
        {
            if (soccerBall != null)
            {
                _initialBallPos = soccerBall.localPosition;
            }
            else
            {
                _initialBallPos = DefaultValue;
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
                soccerBall.Rotate(Vector3.up * (BallRotationSpeed * Time.deltaTime), Space.World);
                soccerBall.Rotate(Vector3.right * (BallRotationSpeed * 0.5f * Time.deltaTime), Space.Self);

                // Subtle float animation
                float newY = _initialBallPos.y + Mathf.Sin(Time.time * FloatSpeed) * FloatAmplitude;
                soccerBall.localPosition = new Vector3(_initialBallPos.x, newY, _initialBallPos.z);
            }            
        }
    }
}
