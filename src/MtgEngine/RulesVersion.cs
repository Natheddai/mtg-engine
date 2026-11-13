using System;

namespace MtgEngine;

/// <summary>Comprehensive Rules pin (I13 version pinning, item 5 of changeset
/// 3a). The single source of truth for the CR edition the engine's rule
/// citations were written against; surfaced in the capabilities manifest
/// alongside the engine and DSL versions. Bump the date (plus CHANGELOG +
/// DECISIONS entries) when adopting a newer CR.</summary>
public static class RulesVersion
{
    /// <summary>Effective date of the pinned Comprehensive Rules edition.</summary>
    public const string EffectiveDate = "2025-11-07";
}
