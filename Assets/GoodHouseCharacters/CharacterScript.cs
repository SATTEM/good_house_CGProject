using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.Characters
{
    public enum CharacterOperation { Move, PlayAnimation, Face, SetVisible }

    [Serializable]
    public sealed class CharacterSpawn
    {
        public string modelId;
        public string objectId;
        public Vector3 position;
        public Vector3 eulerAngles;
        public bool visible = true;
    }

    [Serializable]
    public sealed class CharacterCommand
    {
        public string objectId;
        public CharacterOperation operation;
        public Vector3 vector;
        public string animationId;
        public bool visible;
        public bool run;
    }

    [Serializable]
    public sealed class CharacterStep
    {
        public int index;
        public List<CharacterCommand> commands = new List<CharacterCommand>();
    }

    [Serializable]
    public sealed class CharacterScript
    {
        public List<CharacterSpawn> initialCharacters = new List<CharacterSpawn>();
        public List<CharacterStep> steps = new List<CharacterStep>();
    }
}
