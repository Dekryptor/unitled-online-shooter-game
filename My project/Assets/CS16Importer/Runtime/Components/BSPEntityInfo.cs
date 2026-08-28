using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>Verbatim copy of one entity block from the ENTITIES lump.</summary>
    [AddComponentMenu("CS 1.6 Importer/Entity Info")]
    public class BSPEntityInfo : MonoBehaviour
    {
        public string ClassName;
        public string TargetName;
        public string Target;
        public int EntityIndex = -1;
        public int BrushModelIndex = -1;
        public List<BspKeyValue> Keys = new List<BspKeyValue>();

        public string Get(string key, string fallback = "")
        {
            for (int i = 0; i < Keys.Count; i++)
                if (string.Equals(Keys[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return Keys[i].Value;
            return fallback;
        }

        public void Fill(BspEntity e)
        {
            ClassName = e.ClassName;
            TargetName = e.TargetName;
            Target = e.Target;
            EntityIndex = e.Index;
            BrushModelIndex = e.BrushModelIndex;
            Keys.Clear();
            foreach (var kv in e.Pairs) Keys.Add(new BspKeyValue(kv.Key, kv.Value));
        }
    }
}
