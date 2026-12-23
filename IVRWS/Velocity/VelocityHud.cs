using System.Text;
using Vintagestory.API.Client;

namespace IVRWS.Velocity
{
    /// <summary>Small top-left HUD showing both controllers' speeds. Refreshed ~10 times a second.</summary>
    internal sealed class VelocityHud : HudElement
    {
        private readonly VelocityTracker tracker;
        private readonly InertiaRenderer? inertia;
        private readonly long tickId;
        private readonly StringBuilder sb = new StringBuilder();

        public override string ToggleKeyCombinationCode => null!;
        public override bool Focusable => false;

        public VelocityHud(ICoreClientAPI capi, VelocityTracker tracker, InertiaRenderer? inertia = null) : base(capi)
        {
            this.tracker = tracker;
            this.inertia = inertia;
            Compose();
            tickId = capi.Event.RegisterGameTickListener(_ => Refresh(), 100);
        }

        private void Compose()
        {
            var textBounds = ElementBounds.Fixed(0, 0, 360, 150);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding / 2);
            bg.BothSizing = ElementSizing.FitToChildren;
            bg.WithChildren(textBounds);

            var dialogBounds = ElementStdBounds.AutosizedMainDialog
                .WithAlignment(EnumDialogArea.LeftTop)
                .WithFixedAlignmentOffset(GuiStyle.DialogToScreenPadding, 60);

            SingleComposer = capi.Gui.CreateCompo("ivrws-hud", dialogBounds)
                .AddGameOverlay(bg)
                .AddDynamicText("", CairoFont.WhiteSmallText(), textBounds, "text")
                .Compose();
        }

        private void Refresh()
        {
            if (!IsOpened()) return;
            sb.Clear();
            sb.Append("<strong>VR controller velocity</strong>");
            if (tracker.IsLogging) sb.Append("  <font color=\"#ff6060\">● REC</font>");
            sb.Append('\n');
            Line(tracker.Left, "L");
            Line(tracker.Right, "R");
            if (inertia != null)
            {
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "grip {0}  spacing {1:F2} m  wobble -{2:F0}% (x{3:F2} damp)\n",
                    inertia.GripLocked ? "2H locked" : inertia.TwoHanded ? "2H" : "1H",
                    inertia.HandSpacing, inertia.WobbleReductionPercent, inertia.AngularDampingMultiplier);
            }
            SingleComposer.GetDynamicText("text").SetNewText(sb.ToString());
        }

        private void Line(HandVelocity h, string tag)
        {
            if (!h.Valid)
            {
                sb.Append(tag).Append(": not tracked\n");
                return;
            }
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "{0}: {1,5:F2} m/s  {2,5:F1} rad/s  peak {3:F2} m/s\n",
                tag, h.SmoothedSpeed, h.AngularSpeed, h.PeakSpeed);
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "    v=({0:F2}, {1:F2}, {2:F2})  a={3:F0} m/s²  lag {4:F1} cm\n",
                h.RoomLinear.X, h.RoomLinear.Y, h.RoomLinear.Z, h.Acceleration,
                (inertia?.GetLag(h.RightHand) ?? 0f) * 100f);
        }

        public override void Dispose()
        {
            capi.Event.UnregisterGameTickListener(tickId);
            base.Dispose();
        }
    }
}
