// Geometry-only shadow/depth entry point. Shared with ForwardBase.

            #define SG_FIELD 1
            #if defined(WG_FIELD_CUSTOM)
                #define WG_PLANT 1
            #endif
            #if defined(WG_FIELD_CONSTANT_COLOR)
                #define WG_SURFACE 1
            #endif
            #include "GrassCommon.cginc"
            #include "GrassData.cginc"
            #if defined(SG_FIELD)
            #include "GrassField.cginc"
            #endif
            #define SG_SHADOW_PASS 1
            #include "SilkyGrassFieldProgram.cginc"
