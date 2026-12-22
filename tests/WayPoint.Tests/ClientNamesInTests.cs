// The tests of the one client there is go on calling the parts of its role by its name.
global using VPilotState = WayPoint.Core.Plugins.Contracts.ClientState;
global using VPilotAnswer = WayPoint.Core.Plugins.Contracts.ClientAnswer;
global using MessageKind = WayPoint.Core.Plugins.Contracts.MessageKind;
global using AtcSaid = WayPoint.Core.Plugins.Contracts.AtcSaid;
global using VPilotCommand = WayPoint.Core.NetworkClient.ClientCommand;
global using VPilotFacts = WayPoint.Core.NetworkClient.ClientFacts;
global using VPilotCountdown = WayPoint.Core.NetworkClient.ClientCountdown;
global using VPilotWords = WayPoint.Core.NetworkClient.ClientWords;
global using VPilotHandling = WayPoint.Core.NetworkClient.ClientHandling;
global using ScriptedVPilot = WayPoint.Core.NetworkClient.ScriptedClient;
global using VPilotParts = WayPoint.App.ClientParts;
global using VPilotPluginFolder = WayPoint.App.CompanionFolder;
