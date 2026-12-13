using System.Collections.Generic;
using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>Substrata 原创配乐由 tools/score_substrata.py 生成。菜单与局内独立洗牌。</summary>
    public class MusicPlayer : MonoBehaviour
    {
        /// <summary>总音量 0~1。0 = 静音（设置里调到 0%）。</summary>
        public float Volume = 0.5f;

        public float FadeIn = 1.2f;
        public float FadeOut = 4f;

        /// <summary>两首之间的静默时长（秒）。</summary>
        public float GapMin = 2f;
        public float GapMax = 5f;

        // 资源名都在 Assets/Resources/Music/ 下，一律 ASCII（中文路径打包会出编码问题）
        public static readonly string[] GameTrackPaths =
        {
            "Music/substrata_01", "Music/substrata_02", "Music/substrata_03",
            "Music/substrata_04", "Music/substrata_05", "Music/substrata_06",
            "Music/substrata_07", "Music/substrata_08", "Music/substrata_09",
            "Music/substrata_10", "Music/substrata_11", "Music/substrata_12",
            "Music/substrata_13", "Music/substrata_14", "Music/substrata_15",
        };

        public static readonly string[] MenuTrackPaths =
        {
            "Music/menu_01",
        };

        AudioSource _src;
        readonly List<AudioClip> _game = new List<AudioClip>();
        readonly List<AudioClip> _menu = new List<AudioClip>();
        readonly List<AudioClip> _deck = new List<AudioClip>();

        int _deckPos;
        bool _menuMode;
        float _gapTimer = 1.5f;
        bool _paused;
        bool _stopping;
        float _stopTimer;
        float _stopVolume;
        AudioClip _lastPlayed;

        /// <summary>当前这首还剩多久放完（调试 / 自检用）。</summary>
        public float Remaining
        {
            get
            {
                if (_src == null || _src.clip == null || !_src.isPlaying)
                    return 0f;
                return Mathf.Max(0f, _src.clip.length - _src.time);
            }
        }

        public int GameTrackCount { get { return _game.Count; } }
        public int MenuTrackCount { get { return _menu.Count; } }

        void Awake()
        {
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = false;
            _src.spatialBlend = 0f;      // 纯 2D，不随相机位置变化
            _src.volume = 0f;

            LoadInto(_game, GameTrackPaths);
            LoadInto(_menu, MenuTrackPaths);

            _deck.AddRange(_game);
            Shuffle(_deck);
            Debug.Log("[music] 曲库：游戏 " + _game.Count + " 首 / 菜单 " + _menu.Count + " 首");
        }

        static void LoadInto(List<AudioClip> list, string[] paths)
        {
            for (int i = 0; i < paths.Length; i++)
            {
                AudioClip clip = Resources.Load<AudioClip>(paths[i]);
                if (clip != null)
                    list.Add(clip);
                else
                    Debug.LogWarning("[music] 缺音频: " + paths[i]);
            }
        }

        /// <summary>标题界面用菜单曲库，进游戏换回游戏曲库。切换时淡出当前这首。</summary>
        public void SetMenuMode(bool menu)
        {
            if (_menuMode == menu && _deck.Count > 0)
                return;

            _menuMode = menu;
            _deck.Clear();
            _deck.AddRange(menu ? _menu : _game);
            Shuffle(_deck);
            _deckPos = 0;
            _lastPlayed = null;

            // 正在放的话先淡出，别硬切
            if (_src != null && _src.isPlaying)
            {
                _stopVolume = _src.volume;
                _stopping = true;
                _stopTimer = Mathf.Min(1.6f, FadeOut);
            }
            else
            {
                _gapTimer = 1.0f;
            }
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused)
                return;
            _paused = paused;
            if (_src == null || _src.clip == null)
                return;

            if (paused)
                _src.Pause();
            else
                _src.UnPause();
        }

        /// <summary>设置里改了音量（0 = 关）。</summary>
        public void SetVolume(float v)
        {
            Volume = Mathf.Clamp01(v);
            if (Volume <= 0.01f && _src != null)
            {
                // 静音就直接停掉：不然解压/流式读取还在后台空转
                _src.Stop();
                _stopping = false;
                _gapTimer = 0.6f;
                _src.volume = 0f;
            }
        }

        void Update()
        {
            if (_src == null)
                return;

            float dt = Time.unscaledDeltaTime;   // 暂停时 timeScale = 0，用 scaled 会僵住

            // 淡出进行中：先把声音收到 0 再真正 Stop
            if (_stopping)
            {
                _stopTimer -= dt;
                float k = Mathf.Clamp01(_stopTimer / Mathf.Max(0.01f, Mathf.Min(1.6f, FadeOut)));
                _src.volume = Mathf.Min(Volume, _stopVolume) * k;
                if (_stopTimer <= 0f || !_src.isPlaying)
                {
                    _src.Stop();
                    _stopping = false;
                    _src.volume = 0f;
                    _gapTimer = 0.35f;
                }
                return;
            }

            if (_paused || Volume <= 0.01f)
                return;

            if (!_src.isPlaying)
            {
                _gapTimer -= dt;
                if (_gapTimer <= 0f)
                    PlayNext();
                return;
            }

            // 音量包络：开头淡入 + 结尾淡出
            float t = _src.time;
            float env = 1f;
            if (FadeIn > 0.01f)
                env = Mathf.Min(env, Mathf.Clamp01(t / FadeIn));
            float remain = _src.clip != null ? _src.clip.length - t : 99f;
            if (FadeOut > 0.01f)
                env = Mathf.Min(env, Mathf.Clamp01(remain / FadeOut));

            _src.volume = Volume * Mathf.Clamp01(env);
        }

        void PlayNext()
        {
            if (_deckPos >= _deck.Count)
            {
                // 一轮放完：重洗。第一首别和刚放的那首重复
                Shuffle(_deck);
                _deckPos = 0;
                if (_deck.Count > 1 && _deck[0] == _lastPlayed)
                {
                    AudioClip tmp = _deck[0];
                    _deck[0] = _deck[_deck.Count - 1];
                    _deck[_deck.Count - 1] = tmp;
                }
            }

            while (_deckPos < _deck.Count)
            {
                AudioClip clip = _deck[_deckPos];
                _deckPos++;
                if (clip == null)
                    continue;

                _lastPlayed = clip;
                // 记一笔曲名：试听新曲、或者反馈“这首难听”时，能对着 Player.log 认出是哪首
                Debug.Log("[music] 播放 " + clip.name + "（" + Mathf.RoundToInt(clip.length) + " 秒）");
                _src.clip = clip;
                _src.volume = 0f;
                _src.Play();
                _gapTimer = Random.Range(GapMin, GapMax);
                return;
            }
        }

        static void Shuffle(List<AudioClip> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                AudioClip tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
