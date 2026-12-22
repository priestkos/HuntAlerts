using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using HuntAlerts.Helpers;
using System;
using System.Linq;
using System.Numerics;

namespace HuntAlerts.Windows;

public class BozjaWindow : Window
{
    public HuntTrainMessage? Current { get; set; }

    public BozjaWindow() : base("HuntAlerts Bozja", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        Size          = new Vector2(480, 300);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(360, 180),
            MaximumSize = new Vector2(1000, 1400),
        };
    }

    public void Open(HuntTrainMessage m)
    {
        Current = m;
        IsOpen  = true;
    }

    public override void Draw()
    {
        var m = Current;
        if (m == null)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Subtle);
            ImGui.TextWrapped("No Bozja alert selected.");
            ImGui.PopStyleColor();
            return;
        }

        var label = string.IsNullOrWhiteSpace(m.huntKind) ? "Bozja" : m.huntKind;
        var text  = m.Message ?? "";

        Components.Badge("BOZJA", BadgeStyle.Bozja);
        ImGui.SameLine();
        ImGui.TextUnformatted(label);

        var meta = string.Join("  ·  ", new[]
        {
            m.huntWorld,
            string.IsNullOrWhiteSpace(m.creatureName) ? null : $"by {m.creatureName}",
            m.Posted_Time,
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (meta.Length > 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Subtle);
            ImGui.TextUnformatted(meta);
            ImGui.PopStyleColor();
        }
        ImGui.Spacing();

        var footer = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y * 2;
        var mid    = Math.Max(40f, ImGui.GetContentRegionAvail().Y - footer);
        if (ImGui.BeginChild("##bozjaMsg", new Vector2(0, mid), false))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, string.IsNullOrEmpty(text) ? Theme.Subtle : Theme.Text);
            ImGui.PushTextWrapPos();
            ImGui.TextUnformatted(string.IsNullOrEmpty(text) ? "(no text, just the role ping)" : text);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }
        ImGui.EndChild();

        ImGui.Separator();
        if (Components.ActionButton(FontAwesomeIcon.Copy, "Copy message", ButtonRole.Info))
            ImGui.SetClipboardText($"{label}\n{text}".Trim());

        var images = m.Images ?? [];
        for (var i = 0; i < images.Count; i++)
        {
            if (!ImageLink.TryParse(images[i], out var link)) continue; // saved history can hold unchecked links
            ImGui.SameLine();
            ImGui.PushID(i);
            if (Components.ActionButton(FontAwesomeIcon.Image, images.Count > 1 ? $"Screenshot {i + 1}" : "Open screenshot", ButtonRole.Accent))
                Util.OpenLink(link.AbsoluteUri);
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.TextUnformatted(ImageLink.Describe(link));
                ImGui.EndTooltip();
            }
            ImGui.PopID();
        }

        ImGui.SameLine();
        if (Components.ActionButton(FontAwesomeIcon.Users, "Party Finder", ButtonRole.Success))
            Utilities.OpenPartyFinder();
    }
}
