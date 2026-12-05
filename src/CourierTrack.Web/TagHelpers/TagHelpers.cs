using System.Text;
using CourierTrack.Domain;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace CourierTrack.Web.TagHelpers;

/// <summary>
/// &lt;barcode value="CT4821930562" /&gt; renders a real, scannable Interleaved 2-of-5 (ITF) barcode
/// of the AWB's 10 digits as inline SVG – the same symbology used on carton labels.
/// </summary>
[HtmlTargetElement("barcode", TagStructure = TagStructure.WithoutEndTag)]
public sealed class BarcodeTagHelper : TagHelper
{
    private static readonly string[] Patterns = ["nnwwn", "wnnnw", "nwnnw", "wwnnn", "nnwnw", "wnwnn", "nwwnn", "nnnww", "wnnwn", "nwnwn"];

    public string Value { get; set; } = string.Empty;
    public int Height { get; set; } = 56;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var digits = new string(Value.Where(char.IsDigit).ToArray());
        if (digits.Length % 2 == 1) digits = "0" + digits;

        // Build a list of (isBar, width) modules. Narrow = 1, wide = 3.
        var modules = new List<(bool bar, int w)> { (true, 1), (false, 1), (true, 1), (false, 1) };
        for (var i = 0; i < digits.Length; i += 2)
        {
            var bars = Patterns[digits[i] - '0'];
            var spaces = Patterns[digits[i + 1] - '0'];
            for (var k = 0; k < 5; k++)
            {
                modules.Add((true, bars[k] == 'w' ? 3 : 1));
                modules.Add((false, spaces[k] == 'w' ? 3 : 1));
            }
        }
        modules.AddRange([(true, 3), (false, 1), (true, 1)]);

        var total = modules.Sum(m => m.w);
        var sb = new StringBuilder();
        var x = 0;
        foreach (var (bar, w) in modules)
        {
            if (bar) sb.Append($"<rect x=\"{x}\" y=\"0\" width=\"{w}\" height=\"{Height}\"/>");
            x += w;
        }

        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "barcode");
        output.Attributes.SetAttribute("viewBox", $"0 0 {total} {Height}");
        output.Attributes.SetAttribute("preserveAspectRatio", "none");
        output.Attributes.SetAttribute("role", "img");
        output.Attributes.SetAttribute("aria-label", $"Barcode for {Value}");
        output.Content.SetHtmlContent(sb.ToString());
    }
}

/// <summary>&lt;status-pill status="@s.Status" /&gt; – one consistent badge for shipment status everywhere.</summary>
[HtmlTargetElement("status-pill", TagStructure = TagStructure.WithoutEndTag)]
public sealed class StatusPillTagHelper : TagHelper
{
    public ShipmentStatus Status { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var tone = Status switch
        {
            ShipmentStatus.Delivered => "ok",
            ShipmentStatus.DeliveryFailed or ShipmentStatus.ReturnedToOrigin => "bad",
            ShipmentStatus.Rescheduled => "warn",
            ShipmentStatus.OutForDelivery => "live",
            ShipmentStatus.Cancelled => "muted",
            _ => "info"
        };
        output.TagName = "span";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", $"pill pill-{tone}");
        output.Content.SetContent(Application.Services.TrackingService.Humanize(Status.ToString()));
    }
}

/// <summary>&lt;icon name="truck" /&gt; – references a symbol from the inline SVG sprite in the layout.</summary>
[HtmlTargetElement("icon", TagStructure = TagStructure.WithoutEndTag)]
public sealed class IconTagHelper : TagHelper
{
    public string Name { get; set; } = string.Empty;
    public int Size { get; set; } = 18;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "ico");
        output.Attributes.SetAttribute("width", Size);
        output.Attributes.SetAttribute("height", Size);
        output.Attributes.SetAttribute("aria-hidden", "true");
        output.Content.SetHtmlContent($"<use href=\"#i-{Name}\"></use>");
    }
}
