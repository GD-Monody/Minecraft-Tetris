// Substrata 放置使用四种短击，消行使用柔音槌。
namespace MinecraftTetris
{
    public static class BlockSfxData
    {
        public const int GroupCount = 1;

        /// <summary>组名。SfxPlayer 按这个字符串查索引。</summary>
        public static readonly string[] Groups =
        {
            "tap",
        };

        /// <summary>每组可用的 clip（Resources/Sfx/Place 下的文件名，不带扩展名）。</summary>
        public static readonly string[][] GroupClips =
        {
            new[] { "tap1", "tap2", "tap3", "tap4" },
        };

        /// <summary>音量压到 0.42：它是节奏点，不是主角。</summary>
        public static readonly float[] GroupVolume =
        {
            0.42f,
        };
    }
}
