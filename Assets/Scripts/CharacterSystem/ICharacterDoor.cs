using UnityEngine;

namespace GoodHouse.Characters
{
    // Put a MonoBehaviour implementing this interface on a nearby door.
    public interface ICharacterDoor
    {
        void OpenForCharacter(CharacterActor actor);
    }
}
