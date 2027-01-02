/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
 * CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
 * This source code and its associated documentation contain confidential and
 * proprietary information belonging to OpenFactor Technology Group or its
 * applicable intellectual property rights holder.
 * This material is provided solely for authorised development, maintenance,
 * operation or evaluation purposes, as applicable. No person may reproduce,
 * modify, distribute, disclose, publish or otherwise use this material except
 * as expressly permitted by an applicable written agreement or licence.
 * No ownership rights or licence to any intellectual property are granted
 * by the inclusion of this notice, except as expressly provided in an
 * applicable written agreement or licence.
 * Third-party software, open-source components and customer-owned materials
 * remain subject to their respective ownership rights and applicable licences
 * or agreements.
 * UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
 * ============================================================================
 */
using Insys.BuildingBlocks.Domain;

namespace Insys.General.Domain.Policies;

/// <summary>Where a clause on a quote or policy came from (DOC-007; A-001 design note (i)).</summary>
public static class ClauseSources
{
    /// <summary>Chosen on the quote by the underwriter.</summary>
    public const string Underwriter = "UNDERWRITER";

    /// <summary>Mandatory for the product in the library, so added by itself.</summary>
    public const string Mandatory = "MANDATORY";

    /// <summary>Named by the decision on the quote's referral, a manuscript clause with the decider's wording.</summary>
    public const string Referral = "REFERRAL";

    /// <summary>Added by an endorsement, from its effective date.</summary>
    public const string Endorsement = "ENDORSEMENT";
}

/// <summary>A clause on a quote or a policy version (DOC-007): its library code, where it came from, and, for a manuscript clause, the decider's wording.</summary>
public sealed record CoverClause(string Code, string Source, string? Wording = null);

/// <summary>A clause of the library as General checks a choice against it (the library is in Documents): whether it is a manuscript clause, and mandatory for the product.</summary>
public sealed record ClauseTerms(string Code, bool Manuscript, bool Mandatory);

/// <summary>A clause an endorsement or a referral's decision names: its library code and, for a manuscript clause, the wording written for it.</summary>
public sealed record ClauseRequest(string Code, string? Wording = null);

/// <summary>The clauses an endorsement adds and removes, from its effective date (DOC-007: changed only by endorsement, effective-dated).</summary>
public sealed record ClauseChanges(IReadOnlyList<ClauseRequest>? Add, IReadOnlyList<string>? Remove)
{
    public bool IsEmpty => (Add?.Count ?? 0) == 0 && (Remove?.Count ?? 0) == 0;
}

/// <summary>A version of a policy's clauses (DOC-007): the whole set from a date, made at issue or renewal (no endorsement) or by an endorsement.</summary>
public sealed record PolicyClauseVersion(int Sequence, DateOnly EffectiveFrom, Guid? EndorsementId, IReadOnlyList<CoverClause> Clauses);

/// <summary>
/// The rules of DOC-007 as decided (Ade, 2 January 2027): a clause is a library code for the product; a manuscript clause carries the wording written
/// for it, and any other clause none; mandatory clauses are added by themselves and never removed. A clause carries no premium of its own.
/// </summary>
public static class ClauseRules
{
    public const int LongestWording = 8000;

    /// <summary>The underwriter's choice on a quote, with the product's mandatory clauses added. A manuscript clause is named by a referral's decision.</summary>
    public static Result<IReadOnlyList<CoverClause>> Choose(IReadOnlyList<string> requested, IReadOnlyList<ClauseTerms> library)
    {
        var chosen = new List<CoverClause>();
        foreach (var code in requested.Distinct(StringComparer.Ordinal))
        {
            if (library.FirstOrDefault(c => c.Code == code) is not { } clause)
            {
                return NotInLibrary(code);
            }

            if (clause.Manuscript)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, $"{code} is a manuscript clause: a referral's decider names it, with its wording.");
            }

            chosen.Add(new CoverClause(code, clause.Mandatory ? ClauseSources.Mandatory : ClauseSources.Underwriter));
        }

        chosen.AddRange(library.Where(c => c.Mandatory && chosen.All(x => x.Code != c.Code)).OrderBy(c => c.Code, StringComparer.Ordinal)
            .Select(c => new CoverClause(c.Code, ClauseSources.Mandatory)));
        return chosen;
    }

    /// <summary>The clauses a referral's decision or an endorsement names: library codes only (free text is refused), each manuscript clause with its wording.</summary>
    public static Result<IReadOnlyList<CoverClause>> Named(IReadOnlyList<ClauseRequest> named, IReadOnlyList<ClauseTerms> library, string source)
    {
        if (named.Select(n => n.Code).Distinct(StringComparer.Ordinal).Count() != named.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Each clause is named once.");
        }

        var clauses = new List<CoverClause>();
        foreach (var request in named)
        {
            if (library.FirstOrDefault(c => c.Code == request.Code) is not { } clause)
            {
                return NotInLibrary(request.Code);
            }

            var wording = string.IsNullOrWhiteSpace(request.Wording) ? null : request.Wording.Trim();
            if (clause.Manuscript && (wording is null || wording.Length > LongestWording || wording.Any(ch => char.IsControl(ch) && ch != '\n')))
            {
                return Error.Validation(ErrorCodes.ValidationFailed,
                    $"{request.Code} is a manuscript clause: its wording is written for it, at most {LongestWording} characters without control characters but new lines.");
            }

            if (!clause.Manuscript && wording is not null)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, $"{request.Code} prints the library's wording; only a manuscript clause is given one.");
            }

            clauses.Add(new CoverClause(request.Code, source, wording));
        }

        return clauses;
    }

    /// <summary>The clauses with others added: a code already there stays as it is, unless the new one is a manuscript clause with its own wording.</summary>
    public static IReadOnlyList<CoverClause> With(IReadOnlyList<CoverClause> clauses, IEnumerable<CoverClause> added)
    {
        var result = clauses.ToList();
        foreach (var clause in added)
        {
            var index = result.FindIndex(c => c.Code == clause.Code);
            if (index < 0)
            {
                result.Add(clause);
            }
            else if (clause.Wording is not null)
            {
                result[index] = clause;
            }
        }

        return result;
    }

    private static Error NotInLibrary(string code) =>
        Error.Validation(GeneralErrorCodes.CodeNotInForce, $"{code} is not a clause in force in the clause library for this product: name a clause by its library code.");
}
