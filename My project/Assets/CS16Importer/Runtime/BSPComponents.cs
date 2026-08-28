// -----------------------------------------------------------------------------
//  CS16Importer - BSPComponents.cs
//  Shared plain types used by the runtime components.
//
//  NOTE: every MonoBehaviour lives in its own file under Runtime/Components/.
//  Unity only creates a MonoScript for a class whose name matches its file name,
//  and without a MonoScript the component cannot be serialised into a prefab.
// -----------------------------------------------------------------------------
using System;

namespace CS16Importer
{
    [Serializable]
    public struct BspKeyValue
    {
        public string Key;
        public string Value;
        public BspKeyValue(string k, string v) { Key = k; Value = v; }
    }

    public enum BspTeam
    {
        None = 0,
        CounterTerrorist = 1,
        Terrorist = 2
    }
}
