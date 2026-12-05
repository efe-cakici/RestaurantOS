using System;
using System.Collections.Generic;
using System.Linq;

namespace RestaurantOS.Services;

// Physical seat positions in the visual scene.
public enum VisualSeat
{
    UpperLeft = 1,
    UpperRight = 2,
    LowerLeft = 3,
    LowerRight = 4
}

// Character assigned to an individual guest.
public sealed record CharacterAssignment(
    int GuestSeatNumber,
    string Gender,
    string CharacterId,
    VisualSeat VisualSeat
);

// Complete visual configuration of a table.
public sealed record TableCharacterLayout(
    int MaleCount,
    int FemaleCount,
    string BaseImagePath,
    IReadOnlyList<CharacterAssignment> Assignments
)
{
    public int GuestCount => MaleCount + FemaleCount;
}

public static class CharacterAssignmentService
{
    private static readonly VisualSeat[] MaleSeatOrder =
    {
        VisualSeat.UpperLeft,
        VisualSeat.UpperRight,
        VisualSeat.LowerLeft,
        VisualSeat.LowerRight
    };

    private static readonly VisualSeat[] FemaleSeatOrder =
    {
        VisualSeat.LowerRight,
        VisualSeat.LowerLeft,
        VisualSeat.UpperRight,
        VisualSeat.UpperLeft
    };

    public static TableCharacterLayout CreateLayout(
        IEnumerable<(int SeatNumber, string Gender)> guests)
    {
        ArgumentNullException.ThrowIfNull(guests);

        var orderedGuests = guests
            .OrderBy(g => g.SeatNumber)
            .ToArray();

        if (orderedGuests.Length > 4)
        {
            throw new ArgumentException(
                "A table cannot contain more than four guests.",
                nameof(guests));
        }

        var usedGuestSeats = new HashSet<int>();
        var usedVisualSeats = new HashSet<VisualSeat>();

        var assignments =
            new List<CharacterAssignment>();

        int maleCount = 0;
        int femaleCount = 0;

        foreach (var guest in orderedGuests)
        {
            if (guest.SeatNumber is < 1 or > 4 ||
                !usedGuestSeats.Add(guest.SeatNumber))
            {
                throw new ArgumentException(
                    "Invalid or duplicate guest seat.",
                    nameof(guests));
            }

            string characterId;
            VisualSeat visualSeat;

            switch (guest.Gender)
            {
                case "Male":

                    visualSeat = MaleSeatOrder[maleCount];

                    maleCount++;

                    characterId = $"Male{maleCount:D2}";

                    break;

                case "Female":

                    visualSeat = FemaleSeatOrder[femaleCount];

                    femaleCount++;

                    characterId = $"Female{femaleCount:D2}";

                    break;

                default:

                    throw new ArgumentException(
                        $"Invalid guest gender: {guest.Gender}",
                        nameof(guests));
            }

            if (!usedVisualSeats.Add(visualSeat))
            {
                throw new InvalidOperationException(
                    "Visual seat collision detected.");
            }

            assignments.Add(
                new CharacterAssignment(
                    GuestSeatNumber: guest.SeatNumber,
                    Gender: guest.Gender,
                    CharacterId: characterId,
                    VisualSeat: visualSeat
                ));
        }

        string baseImagePath =
            GetBaseImagePath(maleCount, femaleCount);

        return new TableCharacterLayout(
            MaleCount: maleCount,
            FemaleCount: femaleCount,
            BaseImagePath: baseImagePath,
            Assignments: assignments.AsReadOnly()
        );
    }

    public static string GetBaseImagePath(
        int maleCount,
        int femaleCount)
    {
        if (maleCount is < 0 or > 4 ||
            femaleCount is < 0 or > 4 ||
            maleCount + femaleCount > 4)
        {
            throw new ArgumentException(
                "Invalid table character combination.");
        }

        return
            "Assets/TableDetail/Bases/" +
            $"Table_{maleCount:D2}M_{femaleCount:D2}F.png";
    }

    public static TableCharacterLayout CreateEmptyLayout()
    {
        return CreateLayout(
            Array.Empty<(int SeatNumber, string Gender)>());
    }
}