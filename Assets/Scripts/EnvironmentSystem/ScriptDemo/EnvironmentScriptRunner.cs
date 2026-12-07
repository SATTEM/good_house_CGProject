using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 环境系统脚本化演示与平滑过渡状态机（纯 C# 逻辑，无协程残留风险，支持单元测试）。
/// 负责脚本校验、状态备份、初始化表应用、时间步队列/中断平滑过渡及退出恢复。
/// </summary>
public class EnvironmentScriptRunner
{
    private EnvironmentScript _loadedScript;
    private EnvironmentState _backupState;
    private EnvironmentState _logicalTargetState;

    private bool _isScriptMode;
    private int _nextStepCursor;
    private readonly Queue<EnvironmentStep> _pendingSteps = new Queue<EnvironmentStep>();

    private bool _isTransitioning;
    private EnvironmentStep _activeStep;
    private EnvironmentState _transitionFromState;
    private EnvironmentState _transitionToState;
    private float _transitionDuration;
    private float _transitionElapsed;

    public bool IsScriptMode => _isScriptMode;
    public bool IsTransitioning => _isTransitioning;
    public int QueuedStepCount => _pendingSteps.Count;
    public int RemainingStepCount => _loadedScript == null ? 0 : Math.Max(0, _loadedScript.steps.Count - _nextStepCursor);
    public int ActiveStepIndex => _activeStep != null ? _activeStep.stepIndex : -1;

    public event Action<int> OnStepStarted;
    public event Action<int, bool> OnStepFinished;


    public bool LoadScript(EnvironmentScript script, Func<EnvironmentObjectID, bool> isObjectAvailable, out string error)
    {
        if (_isScriptMode)
        {
            error = "当前处于脚本演示模式，请先调用 ExitScript() 再替换脚本。";
            return false;
        }

        if (script == null)
        {
            error = "脚本对象为空。";
            return false;
        }

        if (script.steps == null)
        {
            error = "脚本时间步列表为空。";
            return false;
        }

        if (script.initialValues != null)
        {
            for (int i = 0; i < script.initialValues.Count; i++)
            {
                EnvironmentInitEntry entry = script.initialValues[i];
                if (entry == null)
                {
                    error = $"初始化表第 {i} 项为空。";
                    return false;
                }

                if (!ValidateObjectAndProperty(entry.objectID, entry.property, isObjectAvailable, out error))
                {
                    error = $"初始化表校验失败：{error}";
                    return false;
                }
            }
        }

        int lastStepIndex = int.MinValue;
        for (int i = 0; i < script.steps.Count; i++)
        {
            EnvironmentStep step = script.steps[i];
            if (step == null || step.commands == null)
            {
                error = $"时间步第 {i} 项或指令列表为空。";
                return false;
            }

            if (step.stepIndex <= lastStepIndex)
            {
                error = $"时间步序号必须严格递增：在索引 {i} 处收到 {step.stepIndex} <= {lastStepIndex}。";
                return false;
            }

            lastStepIndex = step.stepIndex;

            HashSet<string> usedObjectPropertyKeys = new HashSet<string>();
            for (int j = 0; j < step.commands.Count; j++)
            {
                EnvironmentStepCommand cmd = step.commands[j];
                if (cmd == null)
                {
                    error = $"时间步 {step.stepIndex} 中存在空指令。";
                    return false;
                }

                if (!ValidateObjectAndProperty(cmd.objectID, cmd.property, isObjectAvailable, out error))
                {
                    error = $"时间步 {step.stepIndex} 校验失败：{error}";
                    return false;
                }

                string dedupeKey = $"{cmd.objectID}:{cmd.property}";
                if (!usedObjectPropertyKeys.Add(dedupeKey))
                {
                    error = $"时间步 {step.stepIndex} 中对同一属性 {dedupeKey} 重复赋值。";
                    return false;
                }
            }
        }

        _loadedScript = script.Clone();
        error = null;
        return true;
    }


    public bool InitAsScript(
        EnvironmentState currentLiveState,
        EnvironmentState defaultState,
        out EnvironmentState initializedState,
        out string error)
    {
        initializedState = null;

        if (_isScriptMode)
        {
            error = "环境系统已处于脚本演示模式。";
            return false;
        }

        if (_loadedScript == null)
        {
            error = "尚未加载环境演示脚本，请先调用 LoadScript()。";
            return false;
        }

        _backupState = currentLiveState != null ? currentLiveState.Clone() : EnvironmentState.CreateDefault();
        EnvironmentState init = defaultState != null ? defaultState.Clone() : EnvironmentState.CreateDefault();

        if (_loadedScript.initialValues != null)
        {
            for (int i = 0; i < _loadedScript.initialValues.Count; i++)
            {
                EnvironmentInitEntry entry = _loadedScript.initialValues[i];
                ApplyPropertyToState(init, entry.objectID, entry.property, entry.value);
            }
        }

        _isScriptMode = true;
        _nextStepCursor = 0;
        _pendingSteps.Clear();
        _isTransitioning = false;
        _activeStep = null;
        _logicalTargetState = init.Clone();

        initializedState = init;
        error = null;
        return true;
    }


    public bool PerformScript(
        EnvironmentState currentLiveState,
        EnvironmentStepOverlapPolicy overlapPolicy,
        float defaultTransitionDuration,
        out EnvironmentState immediateStateToApply)
    {
        immediateStateToApply = null;

        if (!_isScriptMode || _loadedScript == null)
        {
            return false;
        }

        if (_nextStepCursor >= _loadedScript.steps.Count)
        {
            return false;
        }

        EnvironmentStep nextStep = _loadedScript.steps[_nextStepCursor];
        _nextStepCursor++;

        if (!_isTransitioning)
        {
            StartStepTransition(nextStep, currentLiveState, defaultTransitionDuration, out immediateStateToApply);
            return true;
        }

        // 上一步平滑过渡尚未结束：按既定策略安全处理冲突，防止状态错乱
        switch (overlapPolicy)
        {
            case EnvironmentStepOverlapPolicy.Queue:
                _pendingSteps.Enqueue(nextStep);
                return true;

            case EnvironmentStepOverlapPolicy.InterruptAndSmoothBlend:
                int interruptedIndex = _activeStep != null ? _activeStep.stepIndex : -1;
                _pendingSteps.Clear();
                _isTransitioning = false;
                _activeStep = null;
                if (interruptedIndex >= 0)
                {
                    OnStepFinished?.Invoke(interruptedIndex, false);
                }

                // 从当前实时插值状态平滑衔接到新时间步的目标状态
                StartStepTransition(nextStep, currentLiveState, defaultTransitionDuration, out immediateStateToApply);
                return true;

            case EnvironmentStepOverlapPolicy.SnapAndStartNext:
                EnvironmentState snappedState = _transitionToState != null ? _transitionToState.Clone() : currentLiveState.Clone();
                int snappedIndex = _activeStep != null ? _activeStep.stepIndex : -1;
                _pendingSteps.Clear();
                _isTransitioning = false;
                _activeStep = null;
                if (snappedIndex >= 0)
                {
                    OnStepFinished?.Invoke(snappedIndex, true);
                }

                StartStepTransition(nextStep, snappedState, defaultTransitionDuration, out immediateStateToApply);
                if (immediateStateToApply == null)
                {
                    immediateStateToApply = snappedState;
                }

                return true;

            default:
                _pendingSteps.Enqueue(nextStep);
                return true;
        }
    }


    public bool Tick(float deltaTime, float defaultTransitionDuration, out EnvironmentState updatedState)
    {
        updatedState = null;

        if (!_isScriptMode || !_isTransitioning)
        {
            return false;
        }

        float safeDelta = Math.Max(0f, deltaTime);
        _transitionElapsed += safeDelta;

        float normalized = _transitionDuration <= 0.0001f
            ? 1f
            : Mathf.Clamp01(_transitionElapsed / _transitionDuration);

        // 使用 SmoothStep 使启停变化更加平滑自然
        float smoothT = normalized * normalized * (3f - 2f * normalized);
        updatedState = EnvironmentState.Lerp(_transitionFromState, _transitionToState, smoothT);

        if (normalized >= 1f)
        {
            updatedState = _transitionToState.Clone();
            int finishedStepIndex = _activeStep != null ? _activeStep.stepIndex : -1;
            _isTransitioning = false;
            _activeStep = null;

            if (finishedStepIndex >= 0)
            {
                OnStepFinished?.Invoke(finishedStepIndex, true);
            }

            // 如果队列中还有后续时间步，立即无缝启动下一步过渡
            if (_pendingSteps.Count > 0)
            {
                EnvironmentStep queuedStep = _pendingSteps.Dequeue();
                StartStepTransition(queuedStep, updatedState, defaultTransitionDuration, out EnvironmentState instantNext);
                if (instantNext != null)
                {
                    updatedState = instantNext;
                }
            }
        }

        return true;
    }


    public bool ExitScript(out EnvironmentState restoredState)
    {
        if (!_isScriptMode)
        {
            restoredState = null;
            return false;
        }

        int cancelledStepIndex = _isTransitioning && _activeStep != null ? _activeStep.stepIndex : -1;

        _isScriptMode = false;
        _isTransitioning = false;
        _activeStep = null;
        _pendingSteps.Clear();
        _nextStepCursor = 0;

        restoredState = _backupState != null ? _backupState.Clone() : EnvironmentState.CreateDefault();
        _backupState = null;
        _logicalTargetState = null;

        if (cancelledStepIndex >= 0)
        {
            OnStepFinished?.Invoke(cancelledStepIndex, false);
        }

        return true;
    }


    private void StartStepTransition(
        EnvironmentStep step,
        EnvironmentState fromLiveState,
        float defaultTransitionDuration,
        out EnvironmentState immediateStateToApply)
    {
        immediateStateToApply = null;

        EnvironmentState baseFrom = fromLiveState != null ? fromLiveState.Clone() : EnvironmentState.CreateDefault();
        EnvironmentState target = _logicalTargetState != null ? _logicalTargetState.Clone() : baseFrom.Clone();

        for (int i = 0; i < step.commands.Count; i++)
        {
            EnvironmentStepCommand cmd = step.commands[i];
            ApplyPropertyToState(target, cmd.objectID, cmd.property, cmd.targetValue);
        }

        _logicalTargetState = target.Clone();

        float duration = step.transitionDuration > 0f ? step.transitionDuration : defaultTransitionDuration;
        OnStepStarted?.Invoke(step.stepIndex);

        if (duration <= 0.0001f)
        {
            immediateStateToApply = target.Clone();
            _isTransitioning = false;
            _activeStep = null;
            OnStepFinished?.Invoke(step.stepIndex, true);
            return;
        }

        _activeStep = step;
        _transitionFromState = baseFrom;
        _transitionToState = target;
        _transitionDuration = duration;
        _transitionElapsed = 0f;
        _isTransitioning = true;
    }


    private static bool ValidateObjectAndProperty(
        EnvironmentObjectID objectID,
        EnvironmentPropertyType property,
        Func<EnvironmentObjectID, bool> isObjectAvailable,
        out string error)
    {
        if (!Enum.IsDefined(typeof(EnvironmentObjectID), objectID))
        {
            error = $"未知的环境对象 ID: {objectID}。";
            return false;
        }

        if (!Enum.IsDefined(typeof(EnvironmentPropertyType), property))
        {
            error = $"未知的环境属性类型: {property}。";
            return false;
        }

        if (isObjectAvailable != null && !isObjectAvailable(objectID))
        {
            error = $"环境对象 {objectID} 在配置文件中不可用（NULL 或未启用）。";
            return false;
        }

        if (!EnvironmentObjectIDUtility.IsPropertyValidForObject(objectID, property))
        {
            error = $"环境对象 {objectID} 不支持属性 {property}。";
            return false;
        }

        error = null;
        return true;
    }


    public static void ApplyPropertyToState(
        EnvironmentState state,
        EnvironmentObjectID objectID,
        EnvironmentPropertyType property,
        float value)
    {
        if (state == null)
        {
            return;
        }

        if (state.directionalLight == null)
        {
            state.directionalLight = new DirectionalLightState();
        }

        if (state.weather == null)
        {
            state.weather = new WeatherState();
        }

        if (objectID == EnvironmentObjectID.DirectionalLight)
        {
            switch (property)
            {
                case EnvironmentPropertyType.LightAzimuth:
                    state.directionalLight.azimuth = Mathf.Repeat(value, 360f);
                    break;
                case EnvironmentPropertyType.LightElevation:
                    state.directionalLight.elevation = Mathf.Clamp(value, DirectionalLightObject.MIN_ELEVATION, DirectionalLightObject.MAX_ELEVATION);
                    if (state.directionalLight.useAutoColorTemperature)
                    {
                        state.directionalLight.lightColor = DirectionalLightObject.EvaluateColorByElevation(state.directionalLight.elevation);
                    }
                    break;
                case EnvironmentPropertyType.LightIntensity:
                    state.directionalLight.intensity = Mathf.Clamp(value, 0f, DirectionalLightObject.MAX_INTENSITY);
                    break;
                case EnvironmentPropertyType.LightColorR:
                    state.directionalLight.useAutoColorTemperature = false;
                    state.directionalLight.lightColor.r = Mathf.Clamp01(value);
                    break;
                case EnvironmentPropertyType.LightColorG:
                    state.directionalLight.useAutoColorTemperature = false;
                    state.directionalLight.lightColor.g = Mathf.Clamp01(value);
                    break;
                case EnvironmentPropertyType.LightColorB:
                    state.directionalLight.useAutoColorTemperature = false;
                    state.directionalLight.lightColor.b = Mathf.Clamp01(value);
                    break;
                case EnvironmentPropertyType.TimeOfDay:
                    state.timeOfDay = Mathf.Repeat(value, 24f);
                    state.directionalLight = DirectionalLightObject.ComputeSolarStateForHour(state.timeOfDay);
                    break;
            }
        }
        else if (objectID == EnvironmentObjectID.Weather)
        {
            switch (property)
            {
                case EnvironmentPropertyType.GlobalTemperature:
                    state.weather.globalTemperature = Mathf.Clamp(value, WeatherObject.MIN_TEMPERATURE, WeatherObject.MAX_TEMPERATURE);
                    break;
                case EnvironmentPropertyType.WindSpeed:
                    state.weather.windSpeed = Mathf.Clamp(value, 0f, WeatherObject.MAX_WIND_SPEED);
                    break;
                case EnvironmentPropertyType.WindDirectionX:
                    state.weather.windDirection = new Vector3(value, 0f, state.weather.windDirection.z).normalized;
                    break;
                case EnvironmentPropertyType.WindDirectionZ:
                    state.weather.windDirection = new Vector3(state.weather.windDirection.x, 0f, value).normalized;
                    break;
                case EnvironmentPropertyType.Humidity:
                    state.weather.humidity = Mathf.Clamp(value, 0f, 100f);
                    break;
                case EnvironmentPropertyType.AmbientNoiseDb:
                    state.weather.ambientNoiseDb = Mathf.Clamp(value, 0f, WeatherObject.MAX_NOISE_DB);
                    break;
                case EnvironmentPropertyType.PM25:
                    state.weather.pm25 = Mathf.Clamp(value, 0f, WeatherObject.MAX_PM25);
                    state.weather.aqi = WeatherState.CalculateAqiFromPm25(state.weather.pm25);
                    break;
                case EnvironmentPropertyType.AQI:
                    state.weather.aqi = Mathf.Clamp(value, 0f, WeatherObject.MAX_AQI);
                    break;
                case EnvironmentPropertyType.Rainfall:
                    state.weather.rainfall = Mathf.Clamp(value, 0f, WeatherObject.MAX_RAINFALL);
                    break;
                case EnvironmentPropertyType.Cloudiness:
                    state.weather.cloudiness = Mathf.Clamp01(value);
                    break;
            }
        }
    }
}
