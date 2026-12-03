using System.Collections;
using UnityEngine;

namespace Game.Demo
{
    /// <summary>Saves a timed series of frames from the running game; used to review animation frame by frame.</summary>
    public sealed class ShotSeries : MonoBehaviour
    {
        public static void Run(string prefix, params float[] times)
        {
            var go = new GameObject("ShotSeries");
            var s = go.AddComponent<ShotSeries>();
            s.StartCoroutine(s.Co(prefix, times));
        }

        IEnumerator Co(string prefix, float[] times)
        {
            float t0 = Time.time;
            for (int i = 0; i < times.Length; i++)
            {
                while (Time.time - t0 < times[i]) yield return null;
                ScreenCapture.CaptureScreenshot($"Screenshots/{prefix}_{i}.png");
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
