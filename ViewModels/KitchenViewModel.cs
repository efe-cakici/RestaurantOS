
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RestaurantOS.Models;
using RestaurantOS.Services;

namespace RestaurantOS.ViewModels;

public sealed record KitchenBoardSnapshot(
    long SimulationSecond,
    KitchenBoardCard? Preparing,
    IReadOnlyList<KitchenBoardCard> Ready,
    IReadOnlyList<KitchenBoardCard> Queued
);

public sealed class KitchenViewModel
{
    private readonly KitchenBoardService _boardService = new();

    public KitchenBoardSnapshot? CurrentBoard
    {
        get;
        private set;
    }

    public async Task<KitchenBoardSnapshot> RefreshAsync(
        long simulationSecond)
    {
        var cards = await _boardService.GetBoardAsync(
            simulationSecond);

        CurrentBoard = new KitchenBoardSnapshot(
            SimulationSecond: simulationSecond,

            Preparing: cards.FirstOrDefault(
                c => c.Status == KitchenJobStatus.Preparing),

            Ready: cards
                .Where(c => c.Status == KitchenJobStatus.Ready)
                .OrderBy(c => c.ReadyAtSimulationSecond)
                .ThenBy(c => c.KitchenJobId)
                .ToArray(),

            Queued: cards
                .Where(c => c.Status == KitchenJobStatus.Queued)
                .OrderBy(c => c.QueuedAtSimulationSecond)
                .ThenBy(c => c.KitchenJobId)
                .ToArray()
        );

        return CurrentBoard;
    }
}
