using System.Collections.Generic;
using UnityEngine;

public interface IChangable : ISwitchable
{
    void Up();
    void Down();
    void Set(float value);
    void SetRange(float min, float max);
    void SetUnit(float unit);
}

public abstract class ChangableBase : SwitchableBase, IChangable
{
    public float value = 26f;
    public float unit = 1f;
    public float min_value = 16f;
    public float max_value = 30f;

    protected override void InitValidCommands()
    {
        base.InitValidCommands();
        _validCommands.Add(Command.Up);
        _validCommands.Add(Command.Down);
    }

    public override void Apply(Command command)
    {
        base.Apply(command);
        if (command == Command.Up) Up();
        else if (command == Command.Down) Down();
    }

    public override Dictionary<string, float> Get()
    {
        var dict = base.Get();
        dict.Add("value", value);
        dict.Add("unit", unit);
        dict.Add("min_value", min_value);
        dict.Add("max_value", max_value);
        return dict;
    }

    public virtual void Up() => value = Mathf.Clamp(value + unit, min_value, max_value);
    public virtual void Down() => value = Mathf.Clamp(value - unit, min_value, max_value);
    public void Set(float val) => value = Mathf.Clamp(val, min_value, max_value);
    public void SetRange(float min, float max) { min_value = min; max_value = max; }
    public void SetUnit(float u) { unit = u; }
}