// Geometry-only shadow/depth entry point. Shared with ForwardBase.

            #define SG_FIELD 1
            #if defined(WG_FIELD_CUSTOM)
                #define WG_PLANT 1
            #endif
            #include "GrassCommon.cginc"
            #include "GrassData.cginc"
            #if defined(SG_FIELD)
            #include "GrassTriangles.cginc"
            #endif
            #define SG_SHADOW_PASS 1
            #include "SilkyGrassTrianglesProgram.cginc"
