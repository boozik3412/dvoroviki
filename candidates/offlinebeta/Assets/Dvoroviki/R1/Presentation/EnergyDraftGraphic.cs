#nullable enable
using Dvoroviki.R1.Content;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    // One responsive drawing in the existing puzzle region; no interactions or game state.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EnergyDraftGraphic : MaskableGraphic
    {
        private EnergyPuzzle? map;
        private EnergyDraftPreview? preview;
        private float textScale = 1;
        public void Bind(EnergyPuzzle value, EnergyDraftPreview draft, float scale)
        { map = value; preview = draft; textScale = scale; raycastTarget = false; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); if (map == null || preview == null) return;
            Rect area = rectTransform.rect;
            Vector2 Point(string id) => new Vector2(area.xMin + preview.Horizontal(id) * area.width,
                area.yMax - preview.Vertical(id) * area.height);
            // Draw possible lines first so selected connections remain visible at crossings.
            foreach (EnergyPuzzle.Edge edge in map.Edges)
            {
                if (preview.IsSelected(edge)) continue;
                Vector2 a = Point(edge.A), b = Point(edge.B); float distance = Vector2.Distance(a, b);
                for (float d = 0; d < distance; d += 12 * textScale)
                    Line(mesh, Vector2.Lerp(a, b, d / distance), Vector2.Lerp(a, b, Mathf.Min(d + 6 * textScale, distance) / distance),
                        1.5f * textScale, new Color32(115, 141, 172, 255));
            }
            foreach (EnergyPuzzle.Edge edge in map.Edges)
                if (preview.IsSelected(edge)) Line(mesh, Point(edge.A), Point(edge.B), 4 * textScale, new Color32(100, 220, 238, 255));
        }
        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 colour)
        {
            Vector2 delta = b - a; if (delta.sqrMagnitude < .001f) return;
            Vector2 side = new Vector2(-delta.y, delta.x).normalized * width * .5f;
            int start = mesh.currentVertCount;
            mesh.AddVert(a - side, colour, Vector2.zero); mesh.AddVert(a + side, colour, Vector2.zero);
            mesh.AddVert(b + side, colour, Vector2.zero); mesh.AddVert(b - side, colour, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
