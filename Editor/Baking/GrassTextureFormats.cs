using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace SilkyGrass.Editor
{
    internal static class GrassTextureFormats
    {
        internal static bool SupportsSampling(GraphicsFormat format)
        {
#if UNITY_6000_0_OR_NEWER
            return SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample);
#else
            return SystemInfo.IsFormatSupported(format, FormatUsage.Sample);
#endif
        }
    }
}
