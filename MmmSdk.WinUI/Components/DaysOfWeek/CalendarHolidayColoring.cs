using MmmSdk.Core.Components.Holidays;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MmmSdk.WinUI.Components.DaysOfWeek;

/// <summary>土日祝の色の線を日の下に付ける添付プロパティ</summary>
/// <remarks>
/// 対象は日付の選択欄 (<see cref="CalendarDatePicker"/>)と、カレンダー (<see cref="CalendarView"/>)。
/// 土曜に青、日曜と祝日に赤の線を、日の下に付ける。
/// 日付の選択欄はアプリの既定のスタイルで <see cref="IsEnabledProperty"/> を <see langword="true"/> にして、すべての選択欄に効かせる。
/// 複数の日を選ぶカレンダー (<see cref="CalendarView"/>)は作ったカレンダーに <see cref="SetIsEnabled"/> で付ける。
/// 色は <see cref="WeekdayColors"/> で、曜日のボタンやスケジュールの日付と同じ。
/// 日の数字はカレンダーの内部の描画で書かれ、日ごとに文字の色を変えられない。
/// そのため、日ごとに指定できる「密度の線」 (<see cref="CalendarViewDayItem.SetDensityColors"/>)を使う。
/// </remarks>
public static class CalendarHolidayColoring
{
    /// <summary>土日祝の色付けをするか</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(CalendarHolidayColoring), new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>土日祝の色付けをするかを取得する</summary>
    /// <param name="element">日付の選択欄</param>
    /// <returns>色付けをするなら <see langword="true"/></returns>
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    /// <summary>土日祝の色付けをするかを設定する</summary>
    /// <param name="element">日付の選択欄か、カレンダー。</param>
    /// <param name="value">色付けをするなら <see langword="true"/></param>
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>添付プロパティが変わったら、カレンダーの日ごとのイベントを購読・解除する</summary>
    /// <param name="d">対象</param>
    /// <param name="e">変更の情報</param>
    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // スタイルの再適用などで二重に購読しないよう、先に外す
        switch (d)
        {
            case CalendarDatePicker picker:
                picker.CalendarViewDayItemChanging -= OnDayItemChanging;
                if (e.NewValue is true)
                {
                    picker.CalendarViewDayItemChanging += OnDayItemChanging;
                }
                break;
            case CalendarView view:
                view.CalendarViewDayItemChanging -= OnDayItemChanging;
                if (e.NewValue is true)
                {
                    view.CalendarViewDayItemChanging += OnDayItemChanging;
                }
                break;
        }
    }

    /// <summary>カレンダーの日が作られる・使い回されるたびに日の下の線の色を決める</summary>
    /// <param name="sender">カレンダー</param>
    /// <param name="args">日の情報</param>
    private static void OnDayItemChanging(CalendarView sender, CalendarViewDayItemChangingEventArgs args)
    {
        // 準備が終わった段階でも、もう一度設定する。1 回目だけだと、線が丸まらず、横棒になる (準備が終わった段階を通ると、丸い線になる)
        if (args.Phase == 0)
        {
            args.RegisterUpdateCallback(OnDayItemChanging);
        }

        var item = args.Item;
        var date = DateOnly.FromDateTime(item.Date.Date);
        var theme = sender.ActualTheme == ElementTheme.Dark ? ElementTheme.Dark : ElementTheme.Light;

        // 日の部品は使い回されるので、前の日の線が残らないよう、土日祝でない日は空にして戻す
        if (date.DayOfWeek == DayOfWeek.Sunday || JapaneseHolidays.IsHoliday(date))
        {
            item.SetDensityColors((Windows.UI.Color[])[WeekdayColors.Sunday(theme)]);
        }
        else if (date.DayOfWeek == DayOfWeek.Saturday)
        {
            item.SetDensityColors((Windows.UI.Color[])[WeekdayColors.Saturday(theme)]);
        }
        else
        {
            item.SetDensityColors([]);
        }
    }
}
