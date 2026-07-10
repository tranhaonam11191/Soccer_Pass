using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS.Touch
{
	public static class TouchUtils
	{
		public enum FingerBehavior
		{
			Tap,
			Swipe,
			Hold,
			Drag
		}

		public const float DefaultTapThreshold = 0.2f;
		public const int DefaultReferenceDpi = 200;
#if UNITY_EDITOR
		public const float DefaultSwipeThreshold = 1.0f;
#else
		public const float DefaultSwipeThreshold = 100.0f;
#endif

		public static float ScalingFactor
		{
			get
			{
				var dpi = Screen.dpi;

				if (dpi <= 0)
				{
					return 1.0f;
				}

				return DefaultReferenceDpi / dpi;
			}
		}

		public static FingerBehavior GetFingerBehavior(Vector2 startPoint, Vector2 endPoint, float touchDuration)
		{
			var fast = touchDuration <= DefaultTapThreshold;
			var moved = (endPoint - startPoint).magnitude * ScalingFactor > DefaultSwipeThreshold;

			if (fast)
			{
				if (moved)
					return FingerBehavior.Swipe;
				else
					return FingerBehavior.Tap;
			}
			else
			{
				if (moved)
					return FingerBehavior.Drag;
				else
					return FingerBehavior.Hold;
			}
		}

		public static void RotateByDragging(this Transform rotateTransform, Vector3 mousePositionFrom, Vector3 mousePositionTo, Camera camera)
		{
			mousePositionFrom.z = mousePositionTo.z = Vector3.Distance(camera.transform.position, rotateTransform.position);

			var pointFrom = camera.ScreenToWorldPoint(mousePositionFrom);
			var pointTo = camera.ScreenToWorldPoint(mousePositionTo);
			var dragVector = pointTo - pointFrom;

			var objectToCamDirection = (camera.transform.position - rotateTransform.position).normalized;
			var normal = Vector3.Cross(objectToCamDirection, dragVector.normalized);

			rotateTransform.RotateAround(rotateTransform.position, normal, dragVector.magnitude * 60);
		}
	}
}