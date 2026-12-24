using System;
using System.Linq;
using Polymerium.Avalonia.Widgets;

namespace Polymerium.Avalonia.Services;

// 非插件化模块——所有小工具一次性集中封装，后端共用同一服务；Host 后缀表示一对多。
public class WidgetHostService(PersistenceService persistenceService, IServiceProvider provider)
{
    #region Indicator Constants

    private const string INDICATOR_IS_PINNED = "global.is_pinned";

    #endregion

    public WidgetBase[] CreateWidgets(string key, params Type[] widgetTypes) =>
        [.. widgetTypes.Select(type =>
        {
            var widget = (WidgetBase)Activator.CreateInstance(type)!;
            widget.Context = new WidgetContext(type.Name, provider, this) { Key = key };
            return widget;
        })];

    #region Accessors

    public bool GetIsPinned(string key, string widgetId) =>
        persistenceService.GetWidgetLocalData<bool>(key, widgetId, INDICATOR_IS_PINNED);

    public void SetIsPinned(string key, string widgetId, bool pinned) =>
        persistenceService.SetWidgetLocalData(key, widgetId, INDICATOR_IS_PINNED, pinned);

    public T? GetLocalData<T>(string key, string widgetId, string indicator) =>
        persistenceService.GetWidgetLocalData<T>(key, widgetId, indicator);

    public void SetLocalData<T>(string key, string widgetId, string indicator, T? data) =>
        persistenceService.SetWidgetLocalData(key, widgetId, indicator, data);

    #endregion
}
