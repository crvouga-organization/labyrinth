using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Labyrinth.Player
{
    // A disposable page in the existing voyage book. No update callback.
    internal sealed class AtlasPanel : IDisposable
    {
        readonly Camera camera;
        readonly Func<ViewFrame> current;
        readonly IslandAtlas atlas;
        readonly bool protect;
        readonly VisualElement root = new VisualElement(), scene, tabs, legend, sheet, marker;
        readonly ScrollView pages, details;
        readonly Image mapImage;
        readonly Label sheetTitle, scale, instruction;
        readonly Button previous, closer, farther;
        readonly List<(AtlasNote note, int selected)> history = new List<(AtlasNote, int)>();
        Texture2D texture;
        AtlasMap map;
        Color32[] pixels;
        readonly AtlasWildlife wildlife;
        AtlasNote note;
        int selected = -1, zoom = 1;
        float left, top, edge;

        static Color32 Pixel(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        static Color Ink(int rgb) => Pixel(rgb);

        static VisualElement Box(VisualElement parent, int color = 0, int pad = 0, bool row = false)
        {
            var v = DeckUI.Add(parent, new VisualElement());
            if (color != 0) v.style.backgroundColor = Ink(color);
            if (row) { v.style.flexDirection = FlexDirection.Row; v.style.alignItems = Align.Center; }
            v.style.paddingLeft = v.style.paddingRight = v.style.paddingTop = v.style.paddingBottom = pad;
            return v;
        }

        static void Fill(VisualElement v)
        {
            v.style.flexBasis = 0;
            v.style.flexGrow = 1;
            v.style.minWidth = v.style.minHeight = 0;
        }

        static Label Copy(VisualElement parent, string text, int size = 16, int color = 0xbad3c9)
        {
            var label = DeckUI.Text(parent, text, null);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.fontSize = size;
            label.style.color = Ink(color);
            label.style.flexShrink = 0;
            label.style.marginBottom = 6;
            return label;
        }

        static Button Press(VisualElement parent, string text, Action action, bool primary = false)
        {
            var b = DeckUI.Add(parent, new Button(action) { text = text, enableRichText = false }, "choice");
            if (primary) b.AddToClassList("lab-primary");
            b.style.minHeight = 36;
            b.style.flexShrink = 0;
            b.style.fontSize = 16;
            b.style.marginRight = 5;
            b.style.paddingLeft = b.style.paddingRight = 11;
            return b;
        }

        public AtlasPanel(VisualElement parent, Camera camera, Func<ViewFrame> current, bool hosted,
                          AtlasWildlife wildlife, Action resume)
        {
            this.camera = camera;
            this.current = current;
            this.wildlife = wildlife;
            var snapshot = current().Current;
            atlas = (snapshot.Island as ILayeredIsland)?.Atlas;
            protect = hosted && !snapshot.Won;
            root.StretchToParentSize();
            root.focusable = true;
            root.RegisterCallback<DetachFromPanelEvent>(_ => ReleaseTexture());
            pages = DeckUI.Add(root, new ScrollView(ScrollViewMode.Vertical), "atlas-scroll");
            pages.StretchToParentSize();
            pages.contentContainer.AddToClassList("lab-atlas-content");
            var book = Box(pages, 0x0a2530, 16);
            book.AddToClassList("lab-atlas-book");
            root.RegisterCallback<GeometryChangedEvent>(evt =>
                book.EnableInClassList("lab-atlas-compact", evt.newRect.width < 1060));
            var header = Box(book, row: true);
            header.style.flexWrap = Wrap.Wrap;
            DeckUI.Text(header, "ISLAND SURVEY", "studio");
            var address = Copy(header, "Seed " + StartOptions.Digits(snapshot.Island.Seed), 17, 0xffe3a2);
            address.style.flexGrow = 1;
            address.style.marginLeft = 12;
            if (atlas != null)
            {
                previous = Press(header, "Back", Back);
                previous.SetEnabled(false);
                Press(header, "Inspect scene", () => ShowScene(true), true);
            }
            var exit = Press(header, "Resume   Esc", resume);
            if (atlas == null)
            {
                Copy(book, "Archived chart", 30, 0xffe3a2).style.marginTop = 54;
                Copy(book, AtlasInspector.Legacy, 19);
            }
            else
            {
                tabs = Box(book, row: true);
                tabs.style.flexWrap = Wrap.Wrap;
                tabs.style.marginBottom = 9;
                var body = DeckUI.Add(book, new VisualElement(), "atlas-body");
                var rail = DeckUI.Add(body, new ScrollView(ScrollViewMode.Vertical), "atlas-legend");
                legend = Box(rail, 0x123543, 12);
                var centre = Box(body, 0x061e28, 10);
                centre.AddToClassList("lab-atlas-map");
                var caption = Box(centre, row: true);
                sheetTitle = Copy(caption, "", 20, 0xffe3a2);
                Fill(sheetTitle);
                Copy(caption, "North up", 17, 0xffe3a2);
                var field = Box(centre);
                Fill(field);
                field.style.justifyContent = Justify.Center;
                field.style.alignItems = Align.Center;
                sheet = Box(field);
                sheet.style.flexShrink = 0;
                sheet.style.overflow = Overflow.Hidden;
                mapImage = DeckUI.Add(sheet, new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore });
                mapImage.StretchToParentSize();
                marker = Box(sheet);
                marker.pickingMode = PickingMode.Ignore;
                marker.style.position = Position.Absolute;
                marker.style.width = marker.style.height = 14;
                marker.style.borderTopWidth = marker.style.borderLeftWidth =
                    marker.style.borderBottomWidth = marker.style.borderRightWidth = 2;
                marker.style.borderTopColor = marker.style.borderLeftColor =
                    marker.style.borderBottomColor = marker.style.borderRightColor = Ink(0xfff6dc);
                marker.style.display = DisplayStyle.None;
                field.RegisterCallback<GeometryChangedEvent>(e =>
                {
                    edge = Mathf.Floor(Mathf.Min(e.newRect.width, e.newRect.height));
                    sheet.style.width = sheet.style.height = edge;
                    Place();
                });
                sheet.RegisterCallback<PointerDownEvent>(MapClick);
                var bar = Box(centre, row: true);
                scale = Copy(bar, "");
                Fill(scale);
                farther = Press(bar, "-", () => Zoom(zoom / 2));
                closer = Press(bar, "+", () => Zoom(zoom * 2));
                Press(bar, "Fit", () => Zoom(1));
                var record = Box(body, 0x123543, 12);
                record.AddToClassList("lab-atlas-notes");
                Copy(record, "FIELD NOTES", 14, 0xf4ac50);
                details = DeckUI.Add(record, new ScrollView(ScrollViewMode.Vertical));
                Fill(details);
                scene = Box(root);
                scene.StretchToParentSize();
                scene.style.display = DisplayStyle.None;
                scene.style.alignItems = Align.Center;
                scene.RegisterCallback<PointerDownEvent>(SceneClick);
                instruction = DeckUI.Text(scene, "Click a visible surface   /   Esc to resume", "prompt");
                instruction.pickingMode = PickingMode.Ignore;
                instruction.style.marginTop = 26;
                var returnToMap = Press(scene, "Back to map", () => ShowScene(false));
                returnToMap.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                root.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
                try { Open(AtlasPage.Land); }
                catch { ReleaseTexture(); throw; }
            }
            parent.Add(root);
            exit.schedule.Execute(() => exit.Focus());
        }

        void Open(AtlasPage page)
        {
            if (map != null && page == map.Page) return;
            map = new AtlasMap(atlas, page, protect, map?.Pixels);
            if (!texture)
            {
                texture = new Texture2D(SurveyGrid.Side, SurveyGrid.Side, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Survey sheet"
                };
                mapImage.image = texture;
            }
            pixels ??= new Color32[SurveyGrid.Count];
            // Texture row zero is south. All pointer and export addresses
            // have their origin in the opposite (north-west) corner.
            for (int i = 0; i < pixels.Length; ++i) pixels[i] = Pixel(map.Pixels[AtlasProjection.Pixel(i)]);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            mapImage.MarkDirtyRepaint();
            sheetTitle.text = AtlasMap.Title(page);
            tabs.Clear();
            void Tab(string caption, AtlasPage target, AtlasPage? after = null)
            {
                bool active = target == page || after == page;
                var b = Press(tabs, caption, () => Switch(target), active);
                b.style.flexGrow = 1;
                b.style.unityTextAlign = TextAnchor.MiddleCenter;
            }
            Tab("01   Land", AtlasPage.Land);
            Tab("02   Plants", AtlasPage.Plants, AtlasPage.Regrowth);
            Tab("03   Animals", AtlasPage.Animals, AtlasPage.Wildlife);
            Tab("04   Ancients", AtlasPage.Ancients);
            Tab("05   Ruins", AtlasPage.Ruins);
            Tab("06   Town", AtlasPage.Town);
            legend.Clear();
            if (page is AtlasPage.Plants or AtlasPage.Regrowth or AtlasPage.Animals or AtlasPage.Wildlife)
            {
                var first = page is AtlasPage.Plants or AtlasPage.Regrowth ? AtlasPage.Plants : AtlasPage.Animals;
                var last = first == AtlasPage.Plants ? AtlasPage.Regrowth : AtlasPage.Wildlife;
                Press(legend, "Before ruins", () => Switch(first), page == first);
                Press(legend, "After ruins", () => Switch(last), page == last);
            }
            Copy(legend, "SAMPLE COUNTS", 14, 0xf4ac50).style.marginTop = 9;
            for (int i = 0; i < map.Legend.Count; ++i)
            {
                var key = map.Legend[i];
                var row = Box(legend, row: true);
                row.style.minHeight = 29;
                var chip = Box(row, key.Rgb);
                chip.style.width = chip.style.height = 16;
                chip.style.marginRight = 7;
                Fill(Copy(row, key.Label, 15, 0xffefd0));
                Copy(row, map.Counts[i].ToString("N0"), 15);
            }
            Copy(legend, map.Summary, 17, 0xffe3a2).style.marginTop = 12;
            Copy(legend, "4 m between samples\n±704 m east and north");
            if (page == AtlasPage.Land) Copy(legend, "Land above sea level. Depth below local water.");
            if (map.Regional) Copy(legend, "Shared voyage · 64 m sectors show the dominant activity. Inspect visible surfaces for local detail.", 15, 0xffe3a2);
            Copy(legend, "The world keeps moving.", 15);
            Zoom(zoom);
            if (note == null) Explain();
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            AtlasFlight.Page(map.Page, map.Regional);
#endif
        }

        void Zoom(int value)
        {
            zoom = Mathf.Clamp(value, 1, 16);
            var p = selected < 0 ? new Point(.5f, .5f) : AtlasProjection.Centre(selected);
            float span = 1f / zoom;
            left = Mathf.Clamp(p.X - span * .5f, 0, 1 - span);
            top = Mathf.Clamp(p.Z - span * .5f, 0, 1 - span);
            mapImage.uv = new Rect(left, 1 - top - span, span, span);
            scale.text = $"{zoom}×    /    {SurveyGrid.Step * SurveyGrid.Side / (float)zoom:0.##} m across";
            farther.SetEnabled(zoom > 1);
            closer.SetEnabled(zoom < 16);
            Place();
        }

        void Place()
        {
            marker.style.display = selected < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (selected < 0) return;
            var p = AtlasProjection.Centre(selected);
            marker.style.left = (p.X - left) * zoom * edge - 7;
            marker.style.top = (p.Z - top) * zoom * edge - 7;
        }

        void MapClick(PointerDownEvent e)
        {
            if (e.button != 0 || edge <= 0) return;
            int cell = AtlasProjection.Cell(left + e.localPosition.x / edge / zoom, top + e.localPosition.y / edge / zoom);
            if (cell >= 0) Navigate(new AtlasAddress(map.Page, cell), false);
        }

        void OnKey(KeyDownEvent e)
        {
            if (scene.style.display.value == DisplayStyle.Flex || e.altKey || e.ctrlKey || e.commandKey) return;
            int page = (int)e.keyCode - (int)KeyCode.Alpha1;
            if (e.keyCode == KeyCode.LeftArrow) page = ((int)map.Page + 7) % 8;
            if (e.keyCode == KeyCode.RightArrow) page = ((int)map.Page + 1) % 8;
            if ((uint)page > (int)AtlasPage.Town) return;
            e.StopPropagation();
            Switch((AtlasPage)page);
        }

        internal void Switch(AtlasPage page)
        {
            if (map == null || page == map.Page) return;
            if (selected < 0) { Open(page); root.Focus(); }
            else Navigate(new AtlasAddress(page, selected));
        }

        void Navigate(AtlasAddress at, bool centre = true)
        {
            Open(at.Page);
            Show(AtlasInspector.Read(atlas, at, map), at.Cell, centre);
        }

        void Show(AtlasNote next, int cell, bool centre = true)
        {
            if (note != null)
            {
                if (history.Count == 64) history.RemoveAt(0);
                history.Add((note, selected));
            }
            note = next;
            selected = cell;
            Open(next.At.Page);
            if (centre) Zoom(zoom); else Place();
            Explain();
            root.Focus();
        }

        void Back()
        {
            if (history.Count == 0) return;
            (note, selected) = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            Open(note.At.Page);
            Zoom(zoom);
            Explain();
        }

        void Explain()
        {
            previous.SetEnabled(history.Count != 0);
            details.contentContainer.Clear();
            details.scrollOffset = Vector2.zero;
            if (note == null)
            {
                Copy(details, "Read the island", 25, 0xffe3a2);
                Copy(details, "Click a map point to read its measurements. Change chapters to compare the same spot. Zoom in around your selection for a closer look.");
                Copy(details, "Use the left and right arrow keys to step through time. Press 1 to 8 to jump to a page.");
                Copy(details, "Inspect scene returns to your view. Click a surface to trace the object you can see.");
                Copy(details, "Gold links follow recorded causes. Blue links compare nearby or earlier records.", 16, 0xffe3a2);
                return;
            }
            Copy(details, note.Heading, 22, 0xffe3a2);
            Copy(details, note.Text, 16, 0xe0ede1);
            if (note.Links.Count > 0) Copy(details, "CAUSES AND COMPARISONS", 14, 0xf4ac50).style.marginTop = 12;
            foreach (var link in note.Links)
            {
                var button = Press(details, link.Label, () =>
                {
                    Open(link.To.Page);
                    Show(AtlasInspector.Follow(atlas, link, map), link.To.Cell);
                }, link.Recorded);
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.height = StyleKeyword.Auto;
                button.style.minHeight = 37;
                button.RegisterCallback<FocusInEvent>(_ => details.ScrollTo(button));
            }
        }

        void ShowScene(bool show)
        {
            pages.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            scene.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            instruction.text = "Click a visible surface   /   Esc to resume";
            root.Focus();
        }

        void SceneClick(PointerDownEvent e)
        {
            if (e.button != 0) return;
            try
            {
                var uv = new Vector2(e.localPosition.x / scene.contentRect.width,
                                     1 - e.localPosition.y / scene.contentRect.height);
                if (!AtlasPicker.TryHit(camera, uv, out var hit, out var vertex))
                {
                    instruction.text = "No surface here. Try another point   /   Esc to resume";
                    return;
                }
                var frame = current();
                var view = frame.Current;
                if (vertex is Vector3 v)
                {
                    hit = wildlife.Resolve(hit, new System.Numerics.Vector3(v.x, v.y, v.z), frame.Clock, (float)frame.Seconds,
                                           frame.Passage, Rendering.Swimmers.On(frame.Current.Island, frame.Wind, frame.Rain));
                }
                var result = AtlasInspector.Visible(view.Island, hit, protect, view.Actors);
                Show(result, AtlasProjection.FromScene(view.Island.Frame, hit.World));
                ShowScene(false);
            }
            catch (Exception error)
            {
                Debug.LogWarning(error.Message);
                instruction.text = "Scene inspection unavailable   /   Esc to resume";
            }
        }

        void ReleaseTexture()
        {
            if (texture) Object.Destroy(texture);
            texture = null;
        }

        public void Dispose()
        {
            ReleaseTexture();
            root.RemoveFromHierarchy();
        }
    }
}
