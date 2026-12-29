using System;
using UnityEngine;

namespace SilkyGrass.Editor
{
    [Serializable] internal sealed class GrassAppearance
    {
        [Serializable] internal struct Value
        {
            public string name;
            public Vector4 value;
        }
        [Serializable] internal sealed class Profile
        {
            public bool initialized;
            public Value[] values=Array.Empty<Value>();
            public string[] keywords=Array.Empty<string>();
        }
        public Profile blades=new Profile(), canopy=new Profile();
        internal Profile Get(bool aggregate)=>aggregate?canopy:blades;
        internal void Set(bool aggregate,Profile profile){if(aggregate)canopy=profile;else blades=profile;}
    }
}
