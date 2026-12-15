using LigaCup.Domain.Entities;

namespace LigaCup.ApplicationService.Services;

public static class ParticipationPricing
{
    // Older clients only supplied the per-team amount.
    public static PricingModel Validate(PricingModel? model, int fee)
    {
        var value = model ?? (fee == 0 ? PricingModel.Free : PricingModel.PerTeam);
        RequestValidation.Require(Enum.IsDefined(value) && (value == PricingModel.Free ? fee == 0 : fee > 0),
            "fee", "invalid");
        return value;
    }

    public static int Total(PricingModel model, int unit, int? players, int? limit)
    {
        RequestValidation.Require(players is null or > 0 && !(players > limit)
            && (players.HasValue || model != PricingModel.PerPlayer && limit == null), "playerCount", "invalid");
        if (model != PricingModel.PerPlayer) return unit;
        long total = (long)unit * players!.Value;
        RequestValidation.Require(total <= int.MaxValue, "playerCount", "invalid");
        return (int)total;
    }
}
