using System.Collections.Generic;

public interface ISwitchable : IInteractable
{
    void Switch();
}

public abstract class SwitchableBase : InteractableBase, ISwitchable
{
    public bool switch_state = false; // false为关，true为开

    protected override void InitValidCommands()
    {
        _validCommands.Add(Command.Get);
        _validCommands.Add(Command.Reset);
        _validCommands.Add(Command.Switch);
    }

    public override void Apply(Command command)
    {
        if (command == Command.Switch) Switch();
        else if (command == Command.Reset) Reset();
    }

    public override Dictionary<string, float> Get()
    {
        return new Dictionary<string, float> { { "switch_state", switch_state ? 1f : 0f } };
    }

    public abstract void Switch();

    public override void Reset()
    {
        if (switch_state) Switch();
    }
}