using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using MEC;
using ServerKeybinds;
using UserSettings.ServerSpecific;
using Logger = LabApi.Features.Console.Logger;

var sent = new List<string>();
var delivery = new SettingsDeliveryCoordinator(
    (player, reason) => { sent.Add($"{player.UserId} {reason}"); return 8; },
    _ => false, (_, _) => { });
int checks = 0;
void Expect(bool passed, string name)
{
    if (!passed) throw new InvalidOperationException(name);
    checks++;
}

delivery.Start();
var client = new Player(1);
PlayerEvents.Join(new Player(2) { IsDummy = true });
var host = new Player(3);
host.ReferenceHub.isLocalPlayer = true;
PlayerEvents.Join(host);
Expect(Timing.Count == 0, "Local actors cannot consume delivery attempts");

PlayerEvents.Join(client);
PlayerEvents.Join(client);
Expect(Timing.Count == 1, "Duplicate joins share a single attempt");
Timing.Tick();
Expect(sent.Count == 0, "Wait for nickname synchronisation");
client.IsReady = true;
client.ReferenceHub.connectionToClient = null;
Timing.Tick();
Expect(sent.Count == 0, "Check for a connection before querying its type");
client.ReferenceHub.connectionToClient = new object();
Timing.Tick();
Expect(sent.SequenceEqual(new[] { "player1 join-ready-retry" }), "Send as soon as ready");
Expect(delivery.IsAwaitingAcknowledgement(client, out int attempt) && attempt == 1, "Track first delivery");
ServerSpecificSettingsSync.Report(client.ReferenceHub, SettingsDeliveryCoordinator.WireVersion);
Timing.Tick();
Expect(!delivery.IsAwaitingAcknowledgement(client, out _) && sent.Count == 1, "Status report cancels retry");

var next = new Player(4) { IsReady = true };
PlayerEvents.Join(next);
Timing.Tick();
Timing.Tick();
Expect(sent.Count == 3 && sent[1] == "player4 join" && sent[2] == "player4 join-ack-retry", "Retry an unacknowledged collection");
delivery.AcknowledgeInput(next.ReferenceHub);
Timing.Tick();
Expect(sent.Count == 3 && Timing.Count == 0, "Input cancels acknowledgement retry");

PlayerEvents.Join(client);
client.ReferenceHub.Leave();
Timing.Tick();
Expect(sent.Count == 3 && !delivery.TryGetAudit(client, out _, out _, out _), "Drop departing client and audit");
PlayerEvents.Join(client);
delivery.ResetRound();
Timing.Tick();
Expect(sent.Count == 3, "A previous round cannot deliver to a new one");
PlayerEvents.Join(client);
delivery.Stop();
PlayerEvents.Join(next);
Timing.Tick();
Expect(sent.Count == 3 && Timing.Count == 0 && Logger.Warnings.Count == 0, "Stop unsubscribes and cancels callbacks");
Console.WriteLine($"Passed {checks} join delivery checks.");
