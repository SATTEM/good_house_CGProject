using System.Collections;
using UnityEngine;

namespace GoodHouse.Characters
{
    public sealed class CharacterSwingDoor : MonoBehaviour, ICharacterDoor
    {
        [SerializeField] private Transform hinge = null;
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float seconds = 0.6f;
        private bool opening;

        public void OpenForCharacter(CharacterActor actor)
        {
            if (!opening) StartCoroutine(Open());
        }

        private IEnumerator Open()
        {
            opening = true;
            var target = hinge != null ? hinge : transform;
            var from = target.localRotation;
            var to = from * Quaternion.Euler(0, openAngle, 0);
            float elapsed = 0;
            while (elapsed < seconds)
            {
                elapsed += Time.deltaTime;
                target.localRotation = Quaternion.Slerp(from, to, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, seconds)));
                yield return null;
            }
            target.localRotation = to;
        }
    }
}
