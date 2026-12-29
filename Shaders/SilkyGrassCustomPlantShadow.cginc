// Geometry-only shadow/depth entry point. Shared with ForwardBase.

            #define WG_PLANT 1
            #include "GrassCommon.cginc"
            #include "GrassData.cginc"
            #define SG_SHADOW_PASS 1
            #include "SilkyGrassCustomPlantProgram.cginc"
