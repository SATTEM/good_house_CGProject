using System.Collections.Generic;


/// <summary>
/// 环境对象公共接口，所有受 EnvironmentSystem 管理的环境对象均须实现此接口。
/// </summary>
public interface IEnvironmentObject
{
    EnvironmentObjectID ObjectID { get; }
    string ObjectName { get; }
    bool IsAvailable { get; }


    void Initialize(EnvironmentState defaultState);


    Dictionary<string, float> GetValues();


    bool TryGetProperty(EnvironmentPropertyType property, out float value);


    bool TrySetProperty(EnvironmentPropertyType property, float value);


    void ResetToDefault();
}
