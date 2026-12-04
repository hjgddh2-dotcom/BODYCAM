using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Game.UI
{
    /// <summary>
    /// The way between the stage scenes. It exists from the first frame of any scene and outlives scene changes:
    /// F1 goes back to the stage menu from wherever you are. The list of stages lives here too.
    /// </summary>
    public sealed class StageHub : MonoBehaviour
    {
        public sealed class Stage
        {
            public string scene, tag, title, line;
        }

        public const string MenuScene = "Menu";

        static Stage[] _all;
        public static Stage[] Stages
        {
            get
            {
                if (_all == null)
                {
                    var l = new System.Collections.Generic.List<Stage>(BaseStages);
                    l.Add(new Stage { scene = "__settings", tag = "SETTINGS", title = "SETTINGS", line = "RESOLUTION, MAX FPS   //   TAP TO CHANGE" });
                    _all = l.ToArray();
                }
                return _all;
            }
        }
        static readonly Stage[] BaseStages =
        {
            new Stage { scene = "Stage2_ModelViewer", tag = "STAGE 1-2", title = "MODELS", line = "WEAPONS AND THE OPERATOR   //   ORBIT, PULL APART, TEXTURE CHANNELS" },
            new Stage { scene = "Stage3_Arena", tag = "STAGE 3", title = "THE MAP", line = "HANGAR 7   //   FREE FLIGHT, VIEWPOINTS, DROP IN AS A BODYCAM" },
            new Stage { scene = "Game_Hangar7", tag = "STAGE 4", title = "THE GAME", line = "5 V 5 AGAINST BOTS ON HANGAR 7   //   ONE LIFE PER ROUND" },
            new Stage { scene = "Game_SaltRoad", tag = "STAGE 5", title = "CHARGE", line = "SALT ROAD   //   BUY, THEN SET OR STOP THE CHARGE, 5 V 5" },
            new Stage { scene = "Stage1_LookDev", tag = "EXTRA", title = "CAMERA LOOK", line = "STAGE 1 TEST ROOM   //   THE BODYCAM PICTURE, EFFECT BY EFFECT" },
        };

        static StageHub _instance;
        float _loadedAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("StageHub");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<StageHub>();
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (_instance != null) _instance._loadedAt = Time.unscaledTime;
        }

        public static bool InMenu => SceneManager.GetActiveScene().name == MenuScene;
        /// <summary>The stage menu is part of this build (it is not when a single scene is run on its own).</summary>
        public static bool Available => Application.CanStreamedLevelBeLoaded(MenuScene);

        public static void Open(int index)
        {
            var s = Stages[Mathf.Clamp(index, 0, Stages.Length - 1)];
            if (s.scene == "__settings") { StageMenu.InSettings = true; PlayerPrefs.SetInt("stage_last", index); return; }
            // each stage opens in the mode it was built to show
            if (s.scene == "Game_Hangar7") PlayerPrefs.SetInt("mode", 0);
            if (s.scene == "Game_SaltRoad") PlayerPrefs.SetInt("mode_town", 0);
            PlayerPrefs.SetInt("stage_last", index);
            Load(s.scene);
        }

        public static void Back()
        {
            if (Available) Load(MenuScene);
        }

        static void Load(string scene)
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(scene);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && !InMenu) Back();
        }

        void OnGUI()
        {
            if (InMenu || !Available) return;
            // a reminder that fades: it should not sit in the recording
            float age = Time.unscaledTime - _loadedAt;
            if (age > 7f) return;
            var c = Osd.Dim;
            c.a *= Mathf.Clamp01(7f - age);
            Osd.Label(new Rect(Osd.Width * 0.5f - 300f, 1046f, 600f, 26f), "[F1] STAGE MENU", c, 20, TextAnchor.UpperCenter);
        }
    }
}
