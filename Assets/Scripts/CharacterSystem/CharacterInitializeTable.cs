using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.Characters
{
    [CreateAssetMenu(menuName = "Good House/Character Initialize Table")]
    public sealed class CharacterInitializeTable : ScriptableObject
    {
        public List<CharacterSpawn> initialCharacters = new List<CharacterSpawn>();
    }
}
