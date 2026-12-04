using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.UI
{
    [Serializable]
    public sealed class HouseMetrics
    {
        public string time = "14:32";
        public string weather = "晴 · 26°C";
        public float solarPowerKw = 5.28f;
        public float solarTodayKwh = 32.6f;
        public float solarMonthKwh = 842.4f;
        public float rainStoredTons = 8.4f;
        public float rainTodayLiters = 268f;
        public float rainReusePercent = 72f;
    }

    public interface IHouseDataSource
    {
        HouseMetrics GetMetrics();
    }

    public sealed class SampleHouseDataSource : IHouseDataSource
    {
        public HouseMetrics GetMetrics() { return new HouseMetrics(); }
    }

    [Serializable]
    public sealed class HouseUIPreset
    {
        public string name;
        public string[] visibleGroups;
    }

    // Register top-level groups once. All state changes go through this class.
    public sealed class HouseUIManager : MonoBehaviour
    {
        [SerializeField] private HouseUIPreset[] configuredPresets = new HouseUIPreset[0];
        private readonly Dictionary<string, GameObject> groups = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, HashSet<string>> presets = new Dictionary<string, HashSet<string>>();
        private bool configuredLoaded;

        public event Action<string> CommandRequested;
        public event Action<string> PresetChanged;
        public event Action<HouseMetrics> MetricsUpdated;

        public IHouseDataSource DataSource { get; set; }
        public string CurrentPreset { get; private set; }
        public HouseMetrics CurrentMetrics { get; private set; }

        private void Awake() { LoadConfiguredPresets(); }

        private void LoadConfiguredPresets()
        {
            if (configuredLoaded) return;
            configuredLoaded = true;
            if (configuredPresets == null) return;
            foreach (var preset in configuredPresets)
                if (preset != null && !string.IsNullOrEmpty(preset.name))
                    DefinePreset(preset.name, preset.visibleGroups ?? new string[0]);
        }

        public void Register(string id, GameObject group)
        {
            if (string.IsNullOrEmpty(id) || group == null) throw new ArgumentException("UI group needs an id and object.");
            groups[id] = group;
        }

        public bool SetVisible(string id, bool visible)
        {
            GameObject group;
            if (!groups.TryGetValue(id, out group)) return false;
            group.SetActive(visible);
            return true;
        }

        public bool IsVisible(string id)
        {
            GameObject group;
            return groups.TryGetValue(id, out group) && group.activeSelf;
        }

        public void DefinePreset(string name, params string[] visibleIds)
        {
            presets[name] = new HashSet<string>(visibleIds);
        }

        public void DefinePresetIfMissing(string name, params string[] visibleIds)
        {
            LoadConfiguredPresets();
            if (!presets.ContainsKey(name)) DefinePreset(name, visibleIds);
        }

        public bool ApplyPreset(string name)
        {
            LoadConfiguredPresets();
            HashSet<string> visible;
            if (!presets.TryGetValue(name, out visible)) return false;
            foreach (var pair in groups) pair.Value.SetActive(visible.Contains(pair.Key));
            CurrentPreset = name;
            PresetChanged?.Invoke(name);
            return true;
        }

        // Integration point: subscribers can drive cameras, animations and simulation systems.
        public void Trigger(string command)
        {
            CommandRequested?.Invoke(command);
        }

        public HouseMetrics RefreshMetrics()
        {
            CurrentMetrics = (DataSource ?? (DataSource = new SampleHouseDataSource())).GetMetrics() ?? new HouseMetrics();
            MetricsUpdated?.Invoke(CurrentMetrics);
            return CurrentMetrics;
        }
    }
}
