using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.Characters
{
    [CreateAssetMenu(menuName = "Good House/Character Script")]
    public sealed class CharacterScriptAsset : ScriptableObject
    {
        public List<CharacterStep> steps = new List<CharacterStep>();
    }
}
