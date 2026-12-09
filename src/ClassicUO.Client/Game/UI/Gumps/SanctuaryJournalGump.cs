// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryBackdrop : Control
{
    private readonly Texture2D _texture;
    private readonly int _headerHeight;

    public SanctuaryBackdrop(string name, int width, int height, int headerHeight = 0)
    {
        using var stream = typeof(SanctuaryBackdrop).Assembly.GetManifestResourceStream($"Sanctuary.UI.{name}.png")
            ?? throw new InvalidOperationException($"Missing Sanctuary UI texture: {name}");
        _texture = Texture2D.FromStream(Client.Game.GraphicsDevice, stream);
        _headerHeight = headerHeight;
        Width = width;
        Height = height;
        AcceptMouseInput = CanMove = true;
        WantUpdateSize = false;
    }

    public override bool AddToRenderLists(RenderLists lists, int x, int y, ref float depth)
    {
        var bounds = new Rectangle(x, y, Width, Height);
        float layer = depth;
        lists.AddGumpNoAtlas(batcher =>
        {
            var hue = ShaderHueTranslator.GetHueVector(0);
            if (_headerHeight > 0 && _headerHeight < bounds.Height)
            {
                // The character frame's horizontal rule ends at source row 150.
                int split = _texture.Height * 150 / 1024;
                batcher.Draw(_texture, new Rectangle(x, y, bounds.Width, _headerHeight),
                    new Rectangle(0, 0, _texture.Width, split), hue, layer);
                batcher.Draw(_texture, new Rectangle(x, y + _headerHeight, bounds.Width, bounds.Height - _headerHeight),
                    new Rectangle(0, split, _texture.Width, _texture.Height - split), hue, layer);
            }
            else
            {
                batcher.Draw(_texture, bounds, hue, layer);
            }
            return true;
        });
        return true;
    }

    public override void Dispose()
    {
        if (!IsDisposed)
            _texture.Dispose();
        base.Dispose();
    }
}

internal class SanctuarySheetButton : Control
{
    private readonly Label _label;
    private readonly Action _activate;
    private readonly Line _primaryFill;

    public SanctuarySheetButton(int x, int y, int width, string text, Action activate, bool primary = false,
        int height = 25, byte font = 1, float textScale = 1f, bool wrapCaption = false)
    {
        X = x;
        Y = y;
        Width = width;
        _label = new Label(text, true, 0x481, maxwidth: wrapCaption ? width - 16 : 0,
            font: font, align: wrapCaption ? TEXT_ALIGN_TYPE.TS_CENTER : TEXT_ALIGN_TYPE.TS_LEFT, scale: textScale);
        Height = wrapCaption ? Math.Max(height, _label.Height + 10) : height;
        AcceptMouseInput = true;
        WantUpdateSize = false;
        _activate = activate;
        Add(new Line(0, 0, width, Height, 0xFF557B98) { AcceptMouseInput = false });
        Add(new Line(1, 1, width - 2, Height - 2, 0xFF292D42u) { AcceptMouseInput = false });
        _primaryFill = Add(new Line(1, 1, width - 2, Height - 2, 0xFF335C77u) { AcceptMouseInput = false, IsVisible = primary });
        Add(_label);
        CenterCaption();
    }

    public void SetPrimary(bool primary) => _primaryFill.IsVisible = primary;

    public void SetCaption(string text)
    {
        if (_label.Text == text)
            return;

        _label.Text = text;
        CenterCaption();
    }

    private void CenterCaption()
    {
        _label.X = (Width - _label.Width) / 2;
        _label.Y = (Height - _label.Height) / 2;
    }

    protected override void OnMouseUp(int x, int y, MouseButtonType button)
    {
        if (button == MouseButtonType.Left && MouseIsOver)
        {
            _activate();
            Mouse.CancelDoubleClick = true;
        }
        base.OnMouseUp(x, y, button);
    }
}

internal sealed class SanctuaryJournalGump : Gump
{
    private const ushort Ink = 0x0386;
    private const uint Rule = 0xFF987958;
    private const byte TitleFont = 0, BodyFont = 1;
    private readonly Profile _profile = ProfileManager.CurrentProfile;
    private readonly Dictionary<string, string> _bookmarks;
    private readonly HashSet<string> _read;
    private string _topicId;
    private int _spread, _contentsSpread;
    private bool _changed, _silasDue;
    private SanctuaryBackdrop _book;
    private float _bodyScale;

    private sealed record Passage(string EntryId, int Offset, bool EndsEntry, string Title, string Text, int Y, int HeadingHeight);

    private SanctuaryJournalGump(World world) : base(world, 0, 0)
    {
        _bookmarks = _profile.StoryJournalBookmarks ??= new();
        _read = _profile.StoryJournalReadEntries ??= new();
        WantUpdateSize = false;
        CanMove = CanCloseWithRightClick = true;
        SizeToViewport();
        X = Math.Max(0, (Client.Game.ClientBounds.Width - Width) / 2);
        Y = Math.Max(0, (Client.Game.ClientBounds.Height - Height) / 2);
        UpdateContents();
    }

    public static void Open(World world)
    {
        var book = UIManager.GetGump<SanctuaryJournalGump>();
        if (book == null)
            UIManager.Add(new SanctuaryJournalGump(world));
        else
        {
            book.SetInScreen();
            book.BringOnTop();
        }
    }

    internal void RefreshDiscoveries() => RequestUpdateContents();

    public override void Update()
    {
        var journey = World.Player?.MerydwenJourney ?? default;
        bool due = journey.Stage == MerydwenStage.Waiting
            && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= journey.SilasReturnsUnix;
        if (SizeToViewport() || (_topicId == StoryJournal.Merydwen && due != _silasDue))
            RequestUpdateContents();
        _silasDue = due;
        base.Update();
    }

    private bool SizeToViewport()
    {
        var viewport = Client.Game.ClientBounds;
        int width = Math.Clamp(viewport.Width - 16, 320, 968);
        int height = Math.Clamp(viewport.Height - 16, 260, 660);
        if (width == Width && height == Height)
            return false;
        Width = width;
        Height = height;
        X = Math.Clamp(X, 0, Math.Max(0, viewport.Width - Width));
        Y = Math.Clamp(Y, 0, Math.Max(0, viewport.Height - Height));
        _book?.Dispose();
        _book = null;
        return true;
    }

    protected override void UpdateContents() => DrawSpread(restoreBookmark: true);

    private void DrawSpread(bool restoreBookmark = false)
    {
        if (_book == null)
            _book = Add(new SanctuaryBackdrop("journal-book", Width, Height) { CanCloseWithRightClick = true });
        foreach (var child in Children)
            if (child != _book)
                child.Dispose();

        var player = World.Player;
        var chapters = StoryJournal.Contents.Select(topic => StoryJournal.Read(topic,
                player?.SanctuaryDiscoveries ?? StoryDiscoveries.None,
                player?.SanctuaryDiscoveryOrder ?? Array.Empty<byte>(),
                player?.MerydwenJourney ?? default, player?.GrindJourney ?? default, DateTimeOffset.UtcNow))
            .Where(chapter => chapter.Entries.Count > 0).ToList();
        var selected = chapters.Find(chapter => chapter.Topic.Id == _topicId);
        bool contents = selected == null;
        _topicId = selected?.Topic.Id;
        int inset = (int)(Width * 0.055f);
        int left = inset, right = Width / 2 + inset;
        int pageWidth = Width / 2 - 2 * inset;
        int top = (int)(Height * 0.085f), footer = Height - top - 27;
        _bodyScale = Width >= 780 && Height >= 520 ? 1.15f : 1f;
        string title = contents ? Copy("Contents", "Inhalt", "目次") : TopicTitle(selected.Topic);
        var heading = Add(new Label(title, true, Ink, pageWidth, font: TitleFont, scale: _bodyScale + 0.1f) { X = left, Y = top });
        Add(new SanctuarySheetButton(right + pageWidth - 54, top - 2, 54, Copy("Close", "Schließen", "閉じる"), Dispose));
        int bodyTop = top + Math.Max(28, heading.Height + 7);
        DrawRule(left, bodyTop, pageWidth);
        DrawRule(right, bodyTop, pageWidth);
        bodyTop += 12;

        if (contents)
        {
            _spread = _contentsSpread;
            int spreadCount = DrawContents(chapters, left, right, pageWidth, bodyTop, footer);
            _contentsSpread = _spread;
            DrawNavigation(right, footer, pageWidth, spreadCount);
            Add(new SanctuarySheetButton(left, footer, 84, Copy("Chat Log", "Chatlog", "会話ログ"), () => GameActions.OpenJournal(World)));
            return;
        }

        string status = ChapterStatus(selected.Status);
        if (selected.NextStep.Length != 0)
            status = Copy("Next step", "Nächster Schritt", "次の手がかり");
        if (status.Length != 0)
        {
            var state = Add(new Label(status, true, Ink, pageWidth, font: TitleFont) { X = left, Y = bodyTop });
            bodyTop += state.Height + 4;
        }
        if (selected.NextStep.Length != 0)
        {
            var next = Add(new Label(selected.NextStep, true, Ink, pageWidth, font: BodyFont) { X = left, Y = bodyTop });
            bodyTop += next.Height + 6;
        }
        bodyTop += 6;
        var pages = Paginate(selected, pageWidth, Math.Max(42, footer - bodyTop - 10));
        if (restoreBookmark && _bookmarks.TryGetValue(_topicId, out string bookmark))
            _spread = RestorePage(pages, bookmark) / 2;
        int spreadCountForTopic = (pages.Count + 1) / 2;
        _spread = Math.Clamp(_spread, 0, spreadCountForTopic - 1);
        DrawPage(pages[2 * _spread], left, bodyTop, pageWidth);
        if (2 * _spread + 1 < pages.Count)
            DrawPage(pages[2 * _spread + 1], right, bodyTop, pageWidth);
        var first = pages[2 * _spread][0];
        string anchor = $"{first.EntryId}:{first.Offset}";
        if (_bookmarks.GetValueOrDefault(_topicId) != anchor)
        {
            _bookmarks[_topicId] = anchor;
            _changed = true;
        }
        Add(new SanctuarySheetButton(left, footer, 88, Copy("Contents", "Inhalt", "目次"), () =>
        {
            _topicId = null;
            DrawSpread();
        }));
        DrawNavigation(right, footer, pageWidth, spreadCountForTopic);
    }

    private int DrawContents(List<StoryJournal.Chapter> chapters, int left, int right, int width, int top, int bottom)
    {
        if (chapters.Count == 0)
        {
            _spread = 0;
            Add(new Label(Copy("No stories discovered yet.", "Noch keine Geschichten entdeckt.", "まだ物語を見つけていません。"),
                true, Ink, width, font: BodyFont) { X = left, Y = top });
            return 1;
        }

        const int rowHeight = 44;
        int maxRows = Math.Max(1, (bottom - top - 10) / rowHeight);
        int rows = Math.Min(maxRows, (chapters.Count + 1) / 2);
        int perSpread = 2 * rows;
        int count = (chapters.Count + perSpread - 1) / perSpread;
        _spread = Math.Clamp(_spread, 0, count - 1);
        for (int row = 0; row < perSpread && _spread * perSpread + row < chapters.Count; row++)
        {
            var chapter = chapters[_spread * perSpread + row];
            int x = row < rows ? left : right, y = top + row % rows * rowHeight;
            DrawRule(x, y + rowHeight - 1, width);
            bool unread = chapter.Entries.Any(entry => !_read.Contains(ReadKey(chapter.Topic.Id, entry.Id)));
            string status = ChapterStatus(chapter.Status);
            string marker = unread ? Copy("New", "Neu", "新着") : "";
            if (status.Length != 0)
                marker = unread ? status + " · " + marker : status;
            string title = TopicTitle(chapter.Topic);
            Add(new Label(title, true, Ink, width - 2, font: BodyFont, style: FontStyle.Cropped, scale: _bodyScale)
                { X = x + 1, Y = y + (marker.Length == 0 ? 12 : 3) });
            if (marker.Length != 0)
                Add(new Label(marker, true, Ink, width - 2, font: BodyFont, scale: 0.9f) { X = x + 1, Y = y + 22 });
            var link = Add(new HitBox(x, y, width, rowHeight - 1, alpha: 0.14f));
            link.MouseUp += (_, args) =>
            {
                if (args.Button != MouseButtonType.Left)
                    return;
                _topicId = chapter.Topic.Id;
                _spread = 0;
                DrawSpread(restoreBookmark: true);
            };
        }
        return count;
    }

    private void DrawNavigation(int x, int y, int width, int count)
    {
        if (count <= 1)
            return;
        int buttonWidth = Math.Min(78, width / 3);
        if (_spread > 0)
            Add(new SanctuarySheetButton(x, y, buttonWidth, Copy("Previous", "Zurück", "前へ"), () => Turn(-1)));
        if (_spread + 1 < count)
            Add(new SanctuarySheetButton(x + width - buttonWidth, y, buttonWidth, Copy("Next", "Weiter", "次へ"), () => Turn(1)));
        var number = Add(new Label($"{_spread + 1} / {count}", true, Ink, font: BodyFont) { Y = y + 3 });
        number.X = x + (width - number.Width) / 2;
    }

    private void Turn(int direction)
    {
        if (_topicId == null)
            _contentsSpread += direction;
        else
            _spread += direction;
        DrawSpread();
    }

    private List<List<Passage>> Paginate(StoryJournal.Chapter chapter, int width, int height)
    {
        var pages = new List<List<Passage>> { new() };
        var page = pages[0];
        int y = 0;
        int singleLine = TextHeight("Ag", BodyFont, width);
        int twoLines = TextHeight("Ag\nAg", BodyFont, width);
        int lineAdvance = twoLines - singleLine;
        foreach (var entry in chapter.Entries)
        {
            string title = Copy($"journal.{chapter.Topic.Id}.{entry.Id}.title", entry.Title);
            string body = Copy($"journal.{chapter.Topic.Id}.{entry.Id}.body", entry.Body);
            int headingHeight = TextHeight(title, TitleFont, width) + 5;
            if (y > 0 && height - y < headingHeight + 34)
            {
                page = new();
                pages.Add(page);
                y = 0;
            }

            int offset = 0;
            while (offset < body.Length)
            {
                int caption = offset == 0 ? headingHeight : 0;
                int available = height - y - caption;
                int length = FitText(body.AsSpan(offset), width, available);
                int next = AfterPageBreak(body, offset + length);
                if (next < body.Length && TextHeight(body[next..], BodyFont, width) < twoLines - lineAdvance / 2)
                {
                    // Carry a full line back with a short tail so the next page has enough text to read naturally.
                    if (available >= twoLines + lineAdvance)
                    {
                        length = FitText(body.AsSpan(offset), width, available - lineAdvance);
                        next = AfterPageBreak(body, offset + length);
                    }
                    else if (y > 0)
                    {
                        page = new();
                        pages.Add(page);
                        y = 0;
                        continue;
                    }
                }
                string part = body.Substring(offset, length).TrimEnd();
                page.Add(new(entry.Id, offset, next == body.Length, caption != 0 ? title : null, part, y, caption));
                if (next == body.Length)
                {
                    y += caption + TextHeight(part, BodyFont, width) + 19;
                    break;
                }
                page = new();
                pages.Add(page);
                y = 0;
                offset = next;
            }
        }
        return pages;
    }

    private static int AfterPageBreak(string text, int next)
    {
        while (next < text.Length && char.IsWhiteSpace(text[next]))
            next++;
        return next;
    }

    private int TextHeight(string text, byte font, int width)
    {
        int height = Client.Game.UO.FileManager.Fonts.GetHeightUnicode(font, text, (int)(width / _bodyScale),
            TEXT_ALIGN_TYPE.TS_LEFT, (ushort)FontStyle.None);
        return (int)Math.Ceiling((height + 4) * _bodyScale);
    }

    private int FitText(ReadOnlySpan<char> text, int width, int height)
    {
        if (TextHeight(text.ToString(), BodyFont, width) <= height)
            return text.Length;
        int low = 1, high = text.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (TextHeight(text[..middle].ToString(), BodyFont, width) <= height)
                low = middle;
            else
                high = middle - 1;
        }
        int boundary = low;
        while (boundary > low / 2 && !char.IsWhiteSpace(text[boundary - 1]))
            boundary--;
        int split = boundary > low / 2 ? boundary : low;
        return char.IsHighSurrogate(text[split - 1])
            ? (split > 1 ? split - 1 : Math.Min(2, text.Length)) : split;
    }

    private void DrawPage(List<Passage> page, int x, int y, int width)
    {
        foreach (var part in page)
        {
            if (part.Title != null)
                Add(new Label(part.Title, true, Ink, width, font: TitleFont, scale: _bodyScale) { X = x, Y = y + part.Y });
            Add(new Label(part.Text, true, Ink, width, font: BodyFont, scale: _bodyScale)
                { X = x, Y = y + part.Y + part.HeadingHeight });
            if (part.EndsEntry)
                _changed |= _read.Add(ReadKey(_topicId, part.EntryId));
        }
    }

    private static int RestorePage(List<List<Passage>> pages, string anchor)
    {
        int separator = anchor?.LastIndexOf(':') ?? -1;
        if (separator < 0 || !int.TryParse(anchor.AsSpan(separator + 1), out int offset))
            return 0;
        string id = anchor[..separator];
        for (int i = pages.Count - 1; i >= 0; i--)
            if (pages[i].Any(part => part.EntryId == id && part.Offset <= offset))
                return i;
        return 0;
    }

    private void DrawRule(int x, int y, int width) =>
        Add(new Line(x, y, width, 1, Rule) { AcceptMouseInput = false });

    private static string ChapterStatus(StoryJournal.Status status) => status switch
    {
        StoryJournal.Status.Completed => Copy("Completed", "Abgeschlossen", "完了"),
        StoryJournal.Status.Closed => Copy("Closed", "Beendet", "終了"),
        _ => ""
    };

    private static string ReadKey(string topic, string entry) => $"{topic}/{entry}";
    private static string TopicTitle(StoryJournal.Topic topic) => Copy($"journal.{topic.Id}.title", topic.Title);
    private static string Copy(string key, string english) => SanctuaryLocalization.Text(key, english);
    private static string Copy(string english, string german, string japanese) => SanctuaryLocalization.Ui(english, german, japanese);

    public override void Dispose()
    {
        if (!IsDisposed && _changed && ReferenceEquals(_profile, ProfileManager.CurrentProfile))
            ProfileManager.Save(_profile, ProfileManager.ProfilePath);
        base.Dispose();
    }
}
