using Microsoft.Maui;
using Microsoft.Maui.Handlers;

namespace Duet.App;

/// <summary>
/// Нативные оформления Android: скруглённые тональные поля ввода без подчёркивания.
/// </summary>
public static class DuetAndroidStyles
{
    public static void Configure()
    {
        EntryHandler.Mapper.AppendToMapping("DuetInput", (h, v) => Apply(h.PlatformView, v));
        EditorHandler.Mapper.AppendToMapping("DuetInput", (h, v) => Apply(h.PlatformView, v));
        SearchBarHandler.Mapper.AppendToMapping("DuetInput", (h, v) => Apply(h.PlatformView, v));
        PickerHandler.Mapper.AppendToMapping("DuetInput", (h, v) => Apply(h.PlatformView, v));
        DatePickerHandler.Mapper.AppendToMapping("DuetInput", (h, v) => Apply(h.PlatformView, v));
        TimePickerHandler.Mapper.AppendToMapping("DuetInput", (h, v) => Apply(h.PlatformView, v));
    }

    private static void Apply(Android.Views.View view, IView virtualView)
    {
        view.SetBackgroundResource(Resource.Drawable.duet_input);
        var search = virtualView is Microsoft.Maui.Controls.Entry entry
                     && entry.StyleClass is not null
                     && entry.StyleClass.Contains("SearchInput");
        view.SetPadding(search ? 112 : 42, 26, search ? 230 : 42, 26);
    }
}
