#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Text;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class B1HeroCorrectionNavigationMetricsTests
    {
        [Test]
        public void PreserveActualFullLabelWidthEvidenceBeforeG3Adjustment()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ??
                throw new InvalidOperationException("Owned Unity UI font is missing.");
            var root = new GameObject("B1NavMetrics", typeof(RectTransform), typeof(Canvas));
            var labelObject = new GameObject("MeasuredLabel", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(root.transform, false);
            Text text = labelObject.GetComponent<Text>();
            text.font = font;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.rectTransform.sizeDelta = new Vector2(500f, 100f);
            string[] labels = { "Дом", "Приключения", "Игры", "Друзья" };
            try
            {
                string path = Path.Combine(output, "nav-metrics.csv");
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None);
                using var writer = new StreamWriter(file, new UTF8Encoding(false, true));
                writer.WriteLine("profile,scale,index,label,font_px,preferred_width,button_width,nav_width");
                foreach (HeadquartersV2Profile profile in new[] {
                    HeadquartersV2Profile.GalaxyA17, HeadquartersV2Profile.GalaxyS26Ultra })
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        HeadquartersG3Layout layout = HeadquartersG3Layout.For(profile, scale);
                        for (int index = 0; index < labels.Length; index++)
                        {
                            text.text = labels[index];
                            text.fontSize = Mathf.RoundToInt(18f * scale);
                            Canvas.ForceUpdateCanvases();
                            float preferred = text.preferredWidth;
                            float cell = layout.NavigationButton(index).width;
                            writer.WriteLine(profile + "," + Number(scale) + "," + index +
                                "," + labels[index] + "," + text.fontSize + "," +
                                Number(preferred) + "," + Number(cell) + "," +
                                Number(layout.Navigation.width));
                            Assert.Greater(preferred, 0f);
                            Assert.GreaterOrEqual(cell, 48f);
                        }
                    }
                writer.Flush();
                file.Flush(true);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION_NAV_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "nav-metrics-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact B1 correction nav metrics output required.");
            return expected;
        }
    }
}
