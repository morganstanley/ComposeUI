// Morgan Stanley makes this available to you under the Apache License,
// Version 2.0 (the "License"). You may obtain a copy of the License at
//
//      http://www.apache.org/licenses/LICENSE-2.0.
//
// See the NOTICE file distributed with this work for additional information
// regarding copyright ownership. Unless required by applicable law or agreed
// to in writing, software distributed under the License is distributed on an
// "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express
// or implied. See the License for the specific language governing permissions
// and limitations under the License.

namespace MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

/// <summary>
/// A rule of <see cref="ReservedNameAuthorizer"/>: it either reserves the names that match it for the host,
/// or exempts them from a broader reservation.
/// </summary>
/// <remarks>
/// A name matches if it starts with the prefix and, if there is a suffix, ends with it, and the request is one
/// of the operations of the rule. Names are compared case-sensitively, like the server does.
/// A prefix that ends with <c>/</c> matches the names below that path and the name that is equal to the prefix, but not the path without the slash.
/// </remarks>
public sealed class ReservedNameRule
{
    /// <summary>
    /// Reserves the matching names for the host: only the host may perform the operations on them.
    /// </summary>
    /// <param name="operations">The operations the rule applies to.</param>
    /// <param name="prefix">The start of the matching names.</param>
    /// <param name="suffix">The end of the matching names, or <c>null</c> to match any ending.</param>
    public static ReservedNameRule Reserve(RequestOperation operations, string prefix, string? suffix = null) =>
        new(operations, prefix, suffix, isReserved: true);

    /// <summary>
    /// Lets every client perform the operations on the matching names. Place it before the
    /// <see cref="Reserve"/> rule it is an exception to, because the first matching rule decides.
    /// </summary>
    /// <param name="operations">The operations the rule applies to.</param>
    /// <param name="prefix">The start of the matching names.</param>
    /// <param name="suffix">The end of the matching names, or <c>null</c> to match any ending.</param>
    public static ReservedNameRule Allow(RequestOperation operations, string prefix, string? suffix = null) =>
        new(operations, prefix, suffix, isReserved: false);

    /// <summary>
    /// <c>true</c> if the rule reserves the names for the host, <c>false</c> if it allows every client to use them.
    /// </summary>
    public bool IsReserved { get; }

    internal bool Matches(RequestOperation operation, string name)
    {
        if ((_operations & operation) == RequestOperation.None)
        {
            return false;
        }

        var suffixLength = _suffix?.Length ?? 0;

        // The prefix and the suffix must not overlap, otherwise "a/" and "/b" would match "a/b".
        return name.Length >= _prefix.Length + suffixLength
               && name.StartsWith(_prefix, StringComparison.Ordinal)
               && (_suffix == null || name.EndsWith(_suffix, StringComparison.Ordinal));
    }

    private ReservedNameRule(RequestOperation operations, string prefix, string? suffix, bool isReserved)
    {
        if (operations == RequestOperation.None)
        {
            throw new ArgumentException("The rule must apply to at least one operation.", nameof(operations));
        }

        ArgumentException.ThrowIfNullOrEmpty(prefix);

        if (suffix is { Length: 0 })
        {
            throw new ArgumentException("The suffix must not be empty. Use null to match any ending.", nameof(suffix));
        }

        _operations = operations;
        _prefix = prefix;
        _suffix = suffix;
        IsReserved = isReserved;
    }

    private readonly RequestOperation _operations;
    private readonly string _prefix;
    private readonly string? _suffix;
}
