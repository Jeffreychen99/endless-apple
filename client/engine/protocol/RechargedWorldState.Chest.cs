namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldChest? Chest { get; private set; }
    public int ChestOpenRequestRevision {get;private set;}
    public string? ChestStatus { get; private set; }
    public WorldChestInformation? ChestInformation { get; private set; }
    public string? ChestInformationIssue { get; private set; }
    public WorldActionOutcome ChestOutcome=>chestAction.Outcome;
    public bool ChestPending => chestAction.Command is not null;
    public bool ChestVisible => !chestDismissed && (ChestPending || Chest is not null || ChestStatus is not null);

    private readonly PendingWorldAction<WorldCommand> chestAction = new();
    private Func<int, int, bool>? chestAllowed;
    private (int X, int Y)? chestLocation;
    private int chestGeneration, chestOwned;
    private bool chestDismissed = true;
    private bool ChestReady => LockerReady && !LockerBusy;
    private bool NearChest(int x, int y) => chestAllowed?.Invoke(x, y) == true
        && Player is {} p && Math.Abs(p.X - x) + Math.Abs(p.Y - y) == 1;

    public bool RequestChestOpen(int x, int y)
    {
        if (ChestPending || !ChestReady || !NearChest(x, y))
            return false;

        var command = new WorldCommand(CommandKind.ChestOpen, x, Amount: y, Generation: chestGeneration + 1);
        if (!moves.Writer.TryWrite(command))
            return false;

        chestGeneration++;
        chestLocation = (x, y);
        Chest = null;
        ChestInformation = null;
        ChestInformationIssue = null;
        BeginChest(command, "Opening chest…");
        return true;
    }

    private void BeginChest(WorldCommand command, string status)
    {
        CancelMovementIntent();
        Harvest.Cancel();
        chestAction.Begin(command, NowMilliseconds);
        chestDismissed = false;
        ChestStatus = status;
    }

    public bool CanTransferChest(ItemDescriptor item, int amount, bool take)
    {
        if (ChestPending || !ChestReady || Chest is not {} chest || !NearChest(chest.X, chest.Y)
            || amount is <= 0 or > 16194276)
            return false;

        var stored = chest.Entries.FirstOrDefault(e => e.Descriptor == item)?.Amount ?? 0;
        var owned = Inventory!.Entries.FirstOrDefault(e => e.Descriptor == item)?.Amount ?? 0;
        return take
            ? stored == amount && (long)owned + amount <= int.MaxValue
            : owned >= amount && (long)stored + amount <= 16194276;
    }

    public bool RequestChestTransfer(ItemDescriptor item, int amount, bool take)
    {
        if (!CanTransferChest(item, amount, take))
            return false;

        var command = new WorldCommand(take ? CommandKind.ChestTake : CommandKind.ChestDeposit,
            Chest!.X, Item: item, Amount: amount, Generation: chestGeneration);
        if (!moves.Writer.TryWrite(command))
            return false;

        chestOwned = Inventory!.Entries.FirstOrDefault(e => e.Descriptor == item)?.Amount ?? 0;
        BeginChest(command, take ? "Taking items…" : "Depositing…");
        return true;
    }

    public void DismissChest()
    {
        chestDismissed = true;
        Chest = null;
        ChestInformation = null;
        ChestInformationIssue = null;
        if (chestAction.Sent && chestAction.Command?.Kind is CommandKind.ChestTake or CommandKind.ChestDeposit)
            return;

        chestGeneration++;
        chestAction.Clear();
        chestLocation = null;
        ChestStatus = null;
    }

    private void FinishChest(string status,WorldActionOutcome outcome=WorldActionOutcome.Confirmed)
    {
        chestAction.Clear(outcome);
        ChestStatus = status;
    }

    private void FailChest(string status)
    {
        if (chestAction.Sent && chestAction.Command?.Kind is CommandKind.ChestTake or CommandKind.ChestDeposit)
            InventoryUnsupported = true;
        FinishChest(InventoryUnsupported ? "Transfer not confirmed. Reconnect before changing items." : status,InventoryUnsupported?WorldActionOutcome.Uncertain:WorldActionOutcome.Rejected);
    }

    private bool DispatchChest(WorldCommand command, RechargedSession session, out byte[]? packet)
    {
        packet = null;
        if (command != chestAction.Command || command.Generation != chestGeneration)
            return false;
        if (!ChestReady || chestLocation is not {} at || !NearChest(at.X, at.Y))
        {
            FailChest("Chest is no longer in reach.");
            return false;
        }
        if (command.Kind != CommandKind.ChestOpen
            && (Inventory!.Entries.FirstOrDefault(e => e.Descriptor == command.Item)?.Amount ?? 0) != chestOwned)
        {
            FailChest("Item changed. Select it again.");
            return false;
        }

        packet = command.Kind switch
        {
            CommandKind.ChestOpen => session.OpenChest(at.X, at.Y),
            CommandKind.ChestDeposit => session.DepositChest(at.X, at.Y, command.Item!, command.Amount),
            _ => session.TakeChest(at.X, at.Y, command.Item!)
        };
        chestAction.MarkSent(NowMilliseconds);
        return true;
    }

    private bool ApplyChest(ReadOnlySpan<byte> packet)
    {
        if (packet[0] == 24)
        {
            // There is no verified request identity in this optional packet.
            // Accept it only within an already open chest; it cannot open one,
            // settle a transfer, change contents or affect inventory safety.
            if (chestDismissed || Chest is null)
                return false;
            try
            {
                ChestInformation = WorldChestInformation.Parse(packet);
                ChestInformationIssue = null;
            }
            catch (InvalidDataException)
            {
                ChestInformationIssue = "Special chest details unavailable.";
            }
            return true;
        }

        try
        {
            if (packet[0] == 36)
            {
                var chest = WorldChest.ParseOpen(packet);
                if (!chestAction.Sent || chestAction.Command?.Kind != CommandKind.ChestOpen
                    || chestLocation != (chest.X, chest.Y))
                    return false;
                if (!chestDismissed)
                    Chest = chest;
                FinishChest("Chest opened.");
                return true;
            }
            if (packet[0] == 22 && Chest is {} open && !chestDismissed)
            {
                var snapshot = WorldChest.ReadEntries(packet[2..]);
                Chest = open with { Entries = snapshot };
                return true;
            }
            if (!chestAction.Sent || chestAction.Command is not {} command)
                return false;
            if (packet[0] == 37 && command.Kind == CommandKind.ChestOpen)
            {
                FailChest("This chest cannot be opened.");
                return true;
            }
            // Asynchronous contents snapshot (wire19/58) has no coordinates. It
            // cannot satisfy an opening or a transfer and is only useful in the active chest.
            if (packet[0] == 22)
                return false;

            var take = command.Kind == CommandKind.ChestTake;
            if (packet[0] != (take ? 42 : 2) || command.Kind == CommandKind.ChestOpen
                || command.Item is not {} item || Inventory is not {} bag)
                return false;
            var prefix = take ? 19 : 24;
            if (packet.Length < prefix)
                throw new InvalidDataException("Invalid chest transfer.");
            if (ItemDescriptor.Parse(packet.Slice(2, 10)) != item)
                return false;

            var amount = EoWire.Number(packet.Slice(12, take ? 3 : 4));
            var owned = take ? checked(chestOwned + amount) : EoWire.Number(packet.Slice(16, 4));
            var weight = EoWire.Number(packet.Slice(take ? 15 : 20, 2));
            var capacity = EoWire.Number(packet.Slice(take ? 17 : 22, 2));
            var entries = WorldChest.ReadEntries(packet[prefix..]);
            var expectedOwned = take ? checked(chestOwned + command.Amount) : chestOwned - command.Amount;
            if (owned != expectedOwned || take && amount != command.Amount || !take && amount != command.Amount)
                throw new InvalidDataException("Chest transfer quantity changed.");

            // Other players can change a shared chest concurrently. The supplied
            // listing is authoritative; do not derive its counts from our request.
            var current = bag.Entries.FirstOrDefault(e => e.Descriptor == item)?.Amount ?? 0;
            if (InventoryUnsupported || current != chestOwned && current != owned)
                throw new InvalidDataException("Inventory changed during transfer.");
            var updated = current == 0 && owned > 0
                ? bag.Add(item, owned, weight, capacity)
                : bag.SetAmount(new(item, owned, weight)) with { Capacity = capacity };
            Inventory = updated;
            if (!chestDismissed && chestLocation is {} location)
                Chest = new(location.X, location.Y, entries);
            FinishChest(take ? "Items taken." : "Deposit complete.");
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or OverflowException)
        {
            FailChest("Chest response could not be verified.");
            return true;
        }
    }

    private bool ExpireChest(long now)
    {
        if (!ChestPending || !chestAction.IsDue(now))
            return false;
        FailChest("No response from the chest. Close and try again.");
        return true;
    }

    private void InterruptChest()
    {
        if (ChestPending)
            FailChest("Chest interrupted.");
        chestGeneration++;
        chestDismissed = true;
        Chest = null;
        ChestInformation = null;
        ChestInformationIssue = null;
        chestLocation = null;
    }
}
