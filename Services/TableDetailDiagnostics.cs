using System;
using System.Collections.Generic;
using System.Linq;

namespace RestaurantOS.Services;

public static class TableDetailDiagnostics
{
    public static string Run(TableDetailSnapshot detail)
    {
        var errors = new List<string>();

        int baseCount = 0;
        int foodCount = 0;
        int layoutCount = 0;

        // TEST 1: All 15 table combinations.
        for (int male = 0; male <= 4; male++)
        {
            for (int female = 0; female <= 4 - male; female++)
            {
                string path =
                    CharacterAssignmentService.GetBaseImagePath(
                        male, female);

                if (VisualAssetService.GetImage(path) != null)
                    baseCount++;
                else
                    errors.Add($"Missing or invalid: {path}");
            }
        }

        // TEST 2: All 72 food assets.
        var categories = new[]
        {
            (Code: "MC", Folder: "MainCourses", Count: 20),
            (Code: "ST", Folder: "Starters", Count: 20),
            (Code: "BV", Folder: "Beverages", Count: 16),
            (Code: "DS", Folder: "Desserts", Count: 16)
        };

        foreach (var category in categories)
        {
            for (int i = 1; i <= category.Count; i++)
            {
                string path =
                    $"Assets/TableDetail/Foods/" +
                    $"{category.Folder}/{category.Code}{i:D3}.png";

                if (VisualAssetService.GetImage(path) != null)
                    foodCount++;
                else
                    errors.Add($"Missing or invalid: {path}");
            }
        }

        // TEST 3: All 31 ordered gender combinations.
        for (int count = 0; count <= 4; count++)
        {
            for (int mask = 0; mask < (1 << count); mask++)
            {
                try
                {
                    var guests = Enumerable
                        .Range(1, count)
                        .Select(seat => (
                            SeatNumber: seat,
                            Gender: (mask & (1 << (seat - 1))) == 0
                                ? "Male"
                                : "Female"))
                        .ToArray();

                    var layout =
                        CharacterAssignmentService.CreateLayout(guests);

                    bool valid =
                        layout.GuestCount == count &&
                        layout.Assignments.Count == count &&
                        layout.Assignments
                            .Select(a => a.VisualSeat)
                            .Distinct()
                            .Count() == count;

                    int maleIndex = 0;
                    int femaleIndex = 0;

                    foreach (var guest in guests)
                    {
                        var assignment = layout.Assignments
                            .Single(a =>
                                a.GuestSeatNumber == guest.SeatNumber);

                        bool isMale = guest.Gender == "Male";

                        int index = isMale
                            ? ++maleIndex
                            : ++femaleIndex;

                        int expectedSeat = isMale
                            ? index
                            : 5 - index;

                        string expectedCharacter = isMale
                            ? $"Male{index:D2}"
                            : $"Female{index:D2}";

                        valid &= 
                            (int)assignment.VisualSeat == expectedSeat &&
                            assignment.CharacterId == expectedCharacter &&
                            assignment.Gender == guest.Gender;
                    }

                    if (valid)
                        layoutCount++;
                    else
                        errors.Add($"Invalid layout: {count}/{mask}");
                }
                catch (Exception ex)
                {
                    errors.Add($"Layout error: {ex.Message}");
                }
            }
        }

        // TEST 4: Actual order data.
        var products = detail.Guests
            .SelectMany(g => g.Products)
            .ToArray();

        int validProductCodes = products.Count(product =>
            !string.IsNullOrWhiteSpace(product.ItemCode));

        foreach (var product in products)
        {
            if (string.IsNullOrWhiteSpace(product.ItemCode))
                errors.Add($"Missing code: {product.ItemName}");
        }

        return
            $"Table Detail Diagnostics\n\n" +
            $"Table assets: {baseCount}/15\n" +
            $"Food assets: {foodCount}/72\n" +
            $"Character layouts: {layoutCount}/31\n" +
            $"Order product codes: " +
            $"{validProductCodes}/{products.Length}\n\n" +
            $"Errors: {errors.Count}\n\n" +
            (errors.Count == 0
                ? "ALL TESTS PASSED"
                : string.Join("\n", errors.Take(12)));
    }
}