using HmiBuilder.Core.Models;

namespace HmiBuilder.Services;

/// <summary>外观偏好本地持久化抽象（settings.json）。</summary>
public interface ISettingsStore
{
    /// <summary>读取本地设置；不存在或损坏返回 null。</summary>
    SettingsDto? Load();

    /// <summary>保存设置；失败只记 Trace，不抛异常。</summary>
    void Save(SettingsDto settings);
}
