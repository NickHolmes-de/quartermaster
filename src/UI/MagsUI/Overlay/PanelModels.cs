namespace MagsUI.Overlay;

/// <summary>The panels' models, which their views bind to, each made once for the UI's run.</summary>
internal sealed record PanelModels(
    StatusPanelModel Status,
    VoicePanelModel Voice,
    ConversationPanelModel Conversation,
    HydrogenPanelModel Hydrogen,
    TripFuelPanelModel TripFuel,
    EarningsPanelModel Earnings);
