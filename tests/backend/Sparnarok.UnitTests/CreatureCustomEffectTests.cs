using FluentAssertions;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Domain.Entities;
using Xunit;

namespace Sparnarok.UnitTests;

public class CreatureCustomEffectTests
{
    [Fact]
    public void Exaltation_ActivateAndEnd_ReturnsExhaustionDeltaOnceWhenActive()
    {
        var effect = new CreatureCustomEffect(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Dagas Exaltadas",
            "Exaltation",
            "Suma +1d6 daño radiante mientras está activa.",
            isActive: false,
            exhaustionOnEnd: 2);

        // Ending while inactive returns 0
        effect.End().Should().Be(0);

        effect.Activate();
        effect.IsActive.Should().BeTrue();

        // Ending while active returns ExhaustionOnEnd and deactivates
        effect.End().Should().Be(2);
        effect.IsActive.Should().BeFalse();

        // Second End returns 0 (idempotent)
        effect.End().Should().Be(0);
    }

    [Fact]
    public void Validator_EnforcesBoundedDiceFormulasAndValidKinds()
    {
        var validator = new UpsertCreatureCustomEffectValidator();

        validator.Validate(new UpsertCreatureCustomEffectRequestDto(
            "Anillo de Regeneración",
            "ItemEffect",
            "Cura al principio del turno",
            ExhaustionOnEnd: 0,
            TurnTrigger: "StartOfTurn",
            TriggerEffectType: "Heal",
            TriggerFormula: "1d6+2")).IsValid.Should().BeTrue();

        validator.Validate(new UpsertCreatureCustomEffectRequestDto(
            "Aura",
            "ItemEffect",
            TurnTrigger: "StartOfTurn",
            TriggerEffectType: "Heal",
            TriggerFormula: "5")).IsValid.Should().BeTrue();

        // Anti-DoS oversized formula rejected
        validator.Validate(new UpsertCreatureCustomEffectRequestDto(
            "Exploit",
            "ItemEffect",
            TurnTrigger: "StartOfTurn",
            TriggerEffectType: "Damage",
            TriggerFormula: "999d999")).IsValid.Should().BeFalse();

        // Invalid kind & out-of-range exhaustion rejected
        validator.Validate(new UpsertCreatureCustomEffectRequestDto(
            "Bad",
            "UnknownKind",
            ExhaustionOnEnd: 9)).IsValid.Should().BeFalse();
    }
}
