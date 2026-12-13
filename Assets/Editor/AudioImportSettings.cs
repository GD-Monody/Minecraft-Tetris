using UnityEditor;
using UnityEngine;

namespace MinecraftTetris.EditorTools
{
    /// <summary>保留立体声。WebGL 使用较低的码率，桌面和安卓保留 44.1 kHz。</summary>
    public class AudioImportSettings : AssetPostprocessor
    {
        /// <summary>
        /// 把 Music 目录下的音频强制重导一遍。
        ///
        /// 光改这个 AssetPostprocessor 是不够的：它只在资源**被导入时**才跑，
        /// 已经在库里的音频不会因为脚本改了而重新导入，于是构建还是用旧设置。
        /// 构建脚本在出包前调一次这个。
        /// </summary>
        public static void ReimportAll()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Music" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            Debug.Log("[MinecraftTetris] 音乐重导完成：" + guids.Length + " 个");
        }

        /// <summary>网页版的音乐压缩质量（构建前会按这个值强制重导一遍）。</summary>
        public const float WebGLMusicQuality = 0.35f;

        void OnPreprocessAudio()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.Contains("/Resources/Music/"))
                return;

            var importer = assetImporter as AudioImporter;
            if (importer == null)
                return;

            // 直接改**默认**设置，不再只依赖平台覆盖：
            // 实测 SetOverrideSampleSettings(WebGL, …) 没有落到 .meta 里
            // （platformSettingOverrides 一直是空的），于是网页版一直在用默认的
            // Streaming —— 浏览器不支持流式播放，等于没声音；顺带质量也一直按 0.7 算。
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = WebGLMusicQuality;
            settings.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            settings.sampleRateOverride = 22050;
            // 2022 里 preloadAudioData 挪进了 SampleSettings（AudioImporter 上那个已过时）
            settings.preloadAudioData = false;
            importer.defaultSampleSettings = settings;

            importer.forceToMono = false;
            importer.loadInBackground = true;

            // WebGL 上 Streaming 是不支持的（浏览器没法对 ogg 做随机读取），
            // 照搬的话手机网页版会一首曲子都放不出来，只在控制台留一行警告。
            // 改成「压缩进内存」：压缩数据常驻内存、播放时由浏览器解码，
            // 内存占用和 Streaming 差不多，也是十几首歌里只留压缩包那份。
            var webgl = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.CompressedInMemory,
                compressionFormat = AudioCompressionFormat.Vorbis,
                // 27 MB 的 ogg 只当背景音乐用，0.7 在手机外放上听不出差别，但首屏要多下十几兆
                quality = WebGLMusicQuality,
                sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate,
                sampleRateOverride = 22050,
                preloadAudioData = false,
            };
            importer.SetOverrideSampleSettings(BuildTargetGroup.WebGL, webgl);

            // 桌面 / 安卓给高保真：这两边不缺那二三十兆，而 22kHz / 0.35 会把
            // 钢琴的高频泛音全削掉，听起来像隔着一层棉被（网页版为了首屏才这么压）。
            var hifi = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.CompressedInMemory,
                compressionFormat = AudioCompressionFormat.Vorbis,
                quality = 0.7f,
                sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate,
                sampleRateOverride = 44100,
                preloadAudioData = false,
            };
            importer.SetOverrideSampleSettings(BuildTargetGroup.Standalone, hifi);
            importer.SetOverrideSampleSettings(BuildTargetGroup.Android, hifi);
        }
    }
}
