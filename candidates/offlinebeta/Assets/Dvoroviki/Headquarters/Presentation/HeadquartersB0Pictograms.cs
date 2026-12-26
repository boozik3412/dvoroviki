using System;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Client
{
    public enum HeadquartersPictogram { Satiety, Energy, Mood, Feed, Play, Clean, Rest }

    /// <summary>
    /// Code-drawn meanings from approved V2: fork/knife, bolt, heart,
    /// sandwich, football, water drop, bed. No new raster or production-art claim.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HeadquartersB0Pictograms : MaskableGraphic
    {
        [SerializeField] private HeadquartersPictogram kind;
        public int LastMeshVertexCount { get; private set; }
        public HeadquartersPictogram Kind
        {
            get => kind;
            set
            {
                if (!Enum.IsDefined(typeof(HeadquartersPictogram), value))
                    throw new ArgumentOutOfRangeException(nameof(value));
                kind = value; SetVerticesDirty();
            }
        }
        public string SemanticName
        {
            get
            {
                switch (kind)
                {
                    case HeadquartersPictogram.Satiety: return "Сытость";
                    case HeadquartersPictogram.Energy: return "Бодрость";
                    case HeadquartersPictogram.Mood: return "Настроение";
                    case HeadquartersPictogram.Feed: return "Накормить";
                    case HeadquartersPictogram.Play: return "Поиграть со своим героем";
                    case HeadquartersPictogram.Clean: return "Умыться";
                    default: return "Отдых";
                }
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            switch (kind)
            {
                case HeadquartersPictogram.Satiety:
                    Box(mesh, .22f, .12f, .09f, .66f); Box(mesh, .15f, .59f, .22f, .07f);
                    for (int i = 0; i < 3; i++) Box(mesh, .15f + i * .08f, .64f, .055f, .24f);
                    Box(mesh, .66f, .12f, .07f, .66f);
                    Polygon(mesh, color, new Vector2(.64f, .56f), new Vector2(.79f, .56f),
                        new Vector2(.74f, .92f), new Vector2(.64f, .84f)); break;
                case HeadquartersPictogram.Energy:
                    Polygon(mesh, color, new Vector2(.36f, .08f), new Vector2(.79f, .59f),
                        new Vector2(.56f, .59f), new Vector2(.68f, .94f),
                        new Vector2(.20f, .41f), new Vector2(.45f, .41f)); break;
                case HeadquartersPictogram.Mood:
                    Polygon(mesh, color, new Vector2(.50f, .10f), new Vector2(.13f, .52f),
                        new Vector2(.10f, .73f), new Vector2(.20f, .90f), new Vector2(.36f, .92f),
                        new Vector2(.50f, .77f), new Vector2(.64f, .92f), new Vector2(.80f, .90f),
                        new Vector2(.90f, .73f), new Vector2(.87f, .52f)); break;
                case HeadquartersPictogram.Feed:
                    Box(mesh, .12f, .20f, .76f, .13f, new Color(1f, .75f, .30f));
                    Box(mesh, .12f, .36f, .76f, .13f, new Color(.25f, .82f, .37f));
                    Box(mesh, .12f, .52f, .76f, .12f, new Color(.92f, .32f, .20f));
                    Box(mesh, .12f, .67f, .76f, .15f, new Color(1f, .88f, .56f));
                    for (int i = 0; i < 4; i++) Box(mesh, .20f + i * .16f, .72f, .04f, .025f, Color.white);
                    break;
                case HeadquartersPictogram.Play:
                    Circle(mesh, new Vector2(.5f, .5f), .43f, Color.white);
                    Polygon(mesh, new Color(.08f, .35f, .63f), new Vector2(.38f, .43f),
                        new Vector2(.40f, .62f), new Vector2(.58f, .66f), new Vector2(.69f, .50f),
                        new Vector2(.57f, .35f));
                    Box(mesh, .10f, .44f, .13f, .18f, new Color(.08f, .35f, .63f));
                    Box(mesh, .75f, .44f, .13f, .18f, new Color(.08f, .35f, .63f));
                    Box(mesh, .42f, .80f, .17f, .11f, new Color(.08f, .35f, .63f)); break;
                case HeadquartersPictogram.Clean:
                    Polygon(mesh, new Color(.24f, .83f, 1f), new Vector2(.50f, .95f),
                        new Vector2(.25f, .62f), new Vector2(.14f, .39f), new Vector2(.20f, .18f),
                        new Vector2(.37f, .07f), new Vector2(.63f, .07f), new Vector2(.80f, .18f),
                        new Vector2(.86f, .39f), new Vector2(.75f, .62f));
                    Box(mesh, .30f, .26f, .06f, .20f, Color.white); break;
                case HeadquartersPictogram.Rest:
                    Box(mesh, .12f, .20f, .08f, .58f); Box(mesh, .80f, .20f, .08f, .48f);
                    Box(mesh, .15f, .35f, .70f, .14f); Box(mesh, .22f, .51f, .24f, .14f);
                    Box(mesh, .53f, .77f, .25f, .035f); Box(mesh, .53f, .62f, .25f, .035f);
                    Polygon(mesh, color, new Vector2(.55f, .63f), new Vector2(.59f, .61f),
                        new Vector2(.76f, .78f), new Vector2(.73f, .81f)); break;
            }
            LastMeshVertexCount = mesh.currentVertCount;
        }

        private void Box(VertexHelper mesh, float x, float y, float w, float h) => Box(mesh, x, y, w, h, color);
        private void Box(VertexHelper mesh, float x, float y, float w, float h, Color tint) =>
            Polygon(mesh, tint, new Vector2(x, y), new Vector2(x + w, y),
                new Vector2(x + w, y + h), new Vector2(x, y + h));

        private void Circle(VertexHelper mesh, Vector2 center, float radius, Color tint)
        {
            var points = new Vector2[32];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / points.Length;
                points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            Polygon(mesh, tint, points);
        }

        private void Polygon(VertexHelper mesh, Color tint, params Vector2[] points)
        {
            Rect bounds = GetPixelAdjustedRect(); int first = mesh.currentVertCount;
            foreach (Vector2 point in points)
                mesh.AddVert(new Vector3(bounds.x + point.x * bounds.width, bounds.y + point.y * bounds.height, 0f),
                    tint, Vector2.zero);
            for (int i = 1; i + 1 < points.Length; i++) mesh.AddTriangle(first, first + i, first + i + 1);
        }
    }
}
