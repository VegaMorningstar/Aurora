using System.IO.MemoryMappedFiles;

namespace Aurora
{
    // How strongly the aurora answers the music. The player sets it and the
    // visualizer, a separate process, reads it through a few shared bytes.
    // Nothing is saved: closing the player puts it back in the middle.
    static class Response
    {
        static readonly MemoryMappedViewAccessor Shared =
            MemoryMappedFile.CreateOrOpen("AuroraVisualizer.Response", 4).CreateViewAccessor(0, 4);

        // 0 = calmest, 0.5 = as designed, 1 = liveliest
        public static float Value
        {
            get
            {
                int stored = Shared.ReadInt32(0);
                return stored == 0 ? 0.5f : (stored - 1) / 1000f;      // 0 means never set
            }
            set { Shared.Write(0, (int)(System.Math.Max(0f, System.Math.Min(1f, value)) * 1000 + 0.5f) + 1); }
        }

        // What the sound levels are multiplied by.
        public static float Gain
        {
            get
            {
                float v = Value;
                return v < 0.5f ? 0.15f + 1.7f * v : 1f + 2.4f * (v - 0.5f);
            }
        }
    }
}
