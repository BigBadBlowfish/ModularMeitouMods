using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;

namespace Foreman;

/// <summary>
/// The row of the window a role's name is typed in. The Meitou panels have no text field, and draw over the other interface kit, which has one: so
/// an unseen field of that kit has the keys, and the window shows its text.
/// </summary>
sealed class NameBox(Func<bool> windowOpen, Action openWindow) : IUiExtension
{
    static readonly Vector4 Field = new(0, 0, 0, 0.6f), Frame = new(0.45f, 0.65f, 0.85f, 1);

    string _title = "", _text = "";

    /// <summary>
    /// What to do with the name; null while nothing is asked for.
    /// </summary>
    Action<string>? _named;

    /// <summary>
    /// Counts up to give the field the keys: only a field that is new gets them.
    /// </summary>
    int _field;

    public string Id => "mmm.foreman.names";

    public bool Asking => _named is not null;

    public void Ask(string title, string text, Action<string> named)
    {
        (_title, _text, _named) = (title, text, named);
        _field++;
    }

    public void Draw(IMeitouCanvas ui, UiRect row)
    {
        const float FieldWidth = 280, ButtonWidth = 80;
        float unit = ui.Scale;
        float x = row.X + row.Width - (FieldWidth + 2 * ButtonWidth + 16) * unit;
        ui.Text(ui.FitText(_title, x - row.X - 12 * unit), row.X + 6 * unit, row.Y + 9 * unit);

        var field = new UiRect(x, row.Y + 2 * unit, FieldWidth * unit, 28 * unit);
        ui.Fill(field, Field, 3, Frame);
        string text = ui.FitText(_text, field.Width - 20 * unit, 13);
        ui.Text(text, field.X + 8 * unit, field.Y + 7 * unit, 13);
        ui.Fill(new(field.X + 9 * unit + (text.Length > 0 ? ui.MeasureText(text, 13) : 0), field.Y + 6 * unit, MathF.Max(unit, 1), 16 * unit), Frame);

        // A click outside the window takes the keys away; one on the field gives them back.
        if (ui.ImageButton("name", field, ForemanWindow.Blank) == MeitouClick.Left) _field++;

        x += (FieldWidth + 8) * unit;
        if (ui.Button("name-ok", new(x, field.Y, ButtonWidth * unit, field.Height), "OK", disabled: _text.Trim().Length == 0)) Finish(keep: true);
        if (ui.Button("name-cancel", new(x + (ButtonWidth + 8) * unit, field.Y, ButtonWidth * unit, field.Height), "Cancel")) Finish(keep: false);
    }

    void Finish(bool keep)
    {
        var named = _named;
        _named = null;
        if (keep && _text.Trim().Length > 0) named?.Invoke(_text);
    }

    public void Register(UiRegistration registration)
    {
        string typed = registration.RegisterAction("typed", ctx =>
        {
            if (_named is null || ctx.Kind is not (UiEventKind.Text or UiEventKind.Submit)) return;

            _text = ctx.Text;
            if (ctx.Kind == UiEventKind.Submit) Finish(keep: true);
        });
        registration.Contribute(UiSlots.Overlay, _ =>
        {
            // Esc closes the window before the field gets the key: here it only ends the typing.
            if (Asking && !windowOpen())
            {
                Finish(keep: false);
                openWindow();
            }

            return new UiNode("names", UiNodeKind.Panel)
            {
                Visible = Asking,
                Layer = UiOverlayLayer.Popup,
                Opacity = 0,
                Placement = new UiPlacement(1, 1),
                Children =
                {
                    new UiNode($"name-{_field}", UiNodeKind.TextBox) { Text = _text, Action = typed, MaxLength = Role.NameLength, Focus = true, Placement = new UiPlacement(1, 1) },
                },
            };
        });
    }
}
