using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Xml;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;

namespace NestingPro.CorelBridge;

internal static class VectorPreview
{
    public static void Save(CorelWritePlan plan, string path)
    {
        var pages = plan.Pages.Where(page => !page.Objects.IsEmpty).Select(page =>
        {
            BoundsMm bounds = page.SheetBounds ?? CurveBounds.Of(
                new PartGeometry(page.Objects.SelectMany(item => item.Curves).SelectMany(curve => curve.Contours).ToImmutableArray(),
                    [], ContourFillRule.EvenOdd), default);
            return (Page: page, Bounds: bounds);
        }).ToArray();
        if (pages.Length == 0)
            return;

        double width = pages.Sum(item => item.Bounds.Maximum.X - item.Bounds.Minimum.X + 10);
        double height = pages.Max(item => item.Bounds.Maximum.Y - item.Bounds.Minimum.Y) + 10;
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var svg = XmlWriter.Create(file, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) });
        svg.WriteStartElement("svg", "http://www.w3.org/2000/svg");
        svg.WriteAttributeString("viewBox", FormattableString.Invariant($"0 0 {width:R} {height:R}"));
        double left = 5;
        foreach (var (page, bounds) in pages)
        {
            svg.WriteStartElement("g");
            svg.WriteAttributeString("transform", FormattableString.Invariant(
                $"translate({left - bounds.Minimum.X:R} {bounds.Maximum.Y + 5:R}) scale(1 -1)"));
            if (page.Material is PartGeometry material)
                Draw(material.OuterContours.Concat(material.InnerContours), material.FillRule, "#e7f1f3", "#477181");
            foreach (WriteObject item in page.Objects)
                foreach (WriteVector curve in item.Curves)
                    Draw(curve.Contours, curve.Rule, curve.Toolpath ? "none" : "#73b1a8", "#152957");
            svg.WriteEndElement();
            left += bounds.Maximum.X - bounds.Minimum.X + 10;
        }
        svg.WriteEndElement();

        void Draw(IEnumerable<Contour> paths, ContourFillRule rule, string fill, string stroke)
        {
            var data = new StringBuilder();
            foreach (Contour contour in paths)
            {
                data.Append(CultureInfo.InvariantCulture, $"M {Point(contour.Segments[0].Start)} ");
                foreach (CurveSegment segment in contour.Segments)
                {
                    if (segment is CubicBezier cubic)
                        data.Append(CultureInfo.InvariantCulture, $"C {Point(cubic.Control1)} {Point(cubic.Control2)} {Point(cubic.End)} ");
                    else
                        data.Append(CultureInfo.InvariantCulture, $"L {Point(segment.End)} ");
                }
                if (contour.IsClosed)
                    data.Append("Z ");
            }
            svg.WriteStartElement("path");
            svg.WriteAttributeString("d", data.ToString());
            svg.WriteAttributeString("fill", fill);
            svg.WriteAttributeString("fill-rule", rule == ContourFillRule.EvenOdd ? "evenodd" : "nonzero");
            svg.WriteAttributeString("stroke", stroke);
            svg.WriteAttributeString("stroke-width", "0.2");
            svg.WriteEndElement();
        }

        static string Point(PointMm point) => FormattableString.Invariant($"{point.X:R},{point.Y:R}");
    }
}
