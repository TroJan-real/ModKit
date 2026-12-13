using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using ModKit.Core;

namespace ModKit;

/// <summary>
/// XAML'daki Turkce metinleri her oge ekrana yerlesirken secili dile cevirir (sablonlardaki ogeler dahil).
/// Baglamali (Binding) degerlere dokunmaz; onlar kodda L.T ile cevrilir. Turkcede hic devreye girmez.
/// </summary>
static class UiTranslator
{
    public static void Install()
    {
        if (L.Code == "tr") return;
        // Loaded yalnizca kendi Loaded isleyicisi olan ogelere yayinlanir; SizeChanged ise ekrana yerlesen her ogede
        // (sablonlardan uretilenler dahil) ilk cizimden once gelir. Cevrilen metin anahtar olmadigindan ikinci kez dokunulmaz.
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) => Translate((FrameworkElement)s)));
    }

    static void Translate(FrameworkElement e)
    {
        Swap(e, FrameworkElement.ToolTipProperty);
        switch (e)
        {
            case TextBlock tb:
                if (tb.Inlines.Count > 1 || tb.Inlines.FirstInline is Run { } r && BindingOperations.IsDataBound(r, Run.TextProperty))
                {
                    foreach (var run in tb.Inlines.OfType<Run>()) Swap(run, Run.TextProperty);
                }
                else Swap(tb, TextBlock.TextProperty);
                break;
            case Window w: Swap(w, Window.TitleProperty); break;
            case HeaderedContentControl h: Swap(h, HeaderedContentControl.HeaderProperty); Swap(h, ContentControl.ContentProperty); break;
            case HeaderedItemsControl hi: Swap(hi, HeaderedItemsControl.HeaderProperty); break;
            case ContentControl c: Swap(c, ContentControl.ContentProperty); break;
        }
    }

    static void Swap(DependencyObject o, DependencyProperty p)
    {
        if (o.GetValue(p) is string s && s.Length > 0 && !BindingOperations.IsDataBound(o, p) && L.Has(s))
            o.SetCurrentValue(p, L.T(s));
    }
}
