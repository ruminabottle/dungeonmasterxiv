using System;
using Dalamud.Bindings.ImGui;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>Lets the host choose a campaign before starting a session: the last one hosted unless they pick another or a new one.</summary>
internal sealed class HostCampaignPicker
{
    public const string NewCampaignLabel = "Start a new campaign";

    private readonly HostingCampaign _hosting;

    private readonly UiFonts _fonts;

    public HostCampaignPicker(HostingCampaign hosting, UiFonts fonts)
    {
        _hosting = hosting;
        _fonts = fonts;
    }

    public void Draw()
    {
        var resumable = _hosting.Resumable;
        if (resumable.Count == 0)
        {
            return;
        }

        var chosen = _hosting.Chosen;

        FieldLabel.Draw(_fonts, "Campaign");
        if (ImGui.BeginCombo("##campaign", chosen is null ? NewCampaignLabel : CampaignName.For(chosen, resumable)))
        {
            if (ImGui.Selectable(NewCampaignLabel, chosen is null))
            {
                _hosting.ChooseNew();
            }

            foreach (var campaign in resumable)
            {
                var label = $"{CampaignName.For(campaign, resumable)}###{campaign.CampaignId}";
                if (ImGui.Selectable(label, chosen?.CampaignId == campaign.CampaignId))
                {
                    _hosting.Choose(campaign.CampaignId);
                }
            }

            ImGui.EndCombo();
        }
    }
}
