
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CyLog.Models;

namespace CyLog.Services
{
    public class PhishingAnalyzer : IPhishingAnalyzer
    {
        // Risk thresholds
        private const int MediumRiskThreshold = 3;
        private const int HighRiskThreshold = 6;

        // Known URL shortening services
        private static readonly string[] ShortenedHosts =
        {
            "bit.ly",
            "tinyurl.com",
            "t.co",
            "goo.gl",
            "ow.ly",
            "is.gd"
        };

        // We can make a different way to implement this instead of just a list
        // Common examples of look-alike domains
        private static readonly string[] LookAlikeFragments =
        {
            "paypa1",
            "g00gle",
            "goog1e",
            "micros0ft",
            "rnicrosoft",
            "arnazon",
            "amaz0n",
            "app1e",
            "faceb00k",
            "netf1ix"
        };

        private static readonly Regex UrlPattern = new Regex(
            @"https?://[^\s<>()""']+",
            RegexOptions.IgnoreCase
        );

        public PhishingAnalysisResult Analyze(
            string description,
            string? emailText)
        {
            string email = emailText ?? string.Empty;

            // Analyze both the incident description and pasted email
            string combinedText = $"{description}\n{email}";

            var indicators = new List<string>();
            int score = 0;

            // 1. Urgent wording
            AddIndicator(
                indicators,
                ref score,
                Regex.IsMatch(
                    combinedText,
                    @"\b(urgent|immediately|action required|verify now|account suspended)\b",
                    RegexOptions.IgnoreCase
                ),
                "Urgent wording",
                2
            );

            // 2. Sender and Reply-To mismatch
            string? sender = GetHeader(email, "From");
            string? replyTo = GetHeader(email, "Reply-To");

            string? senderDomain = ExtractEmailDomain(sender);
            string? replyToDomain = ExtractEmailDomain(replyTo);

            AddIndicator(
                indicators,
                ref score,
                senderDomain != null &&
                replyToDomain != null &&
                !string.Equals(
                    senderDomain,
                    replyToDomain,
                    StringComparison.OrdinalIgnoreCase
                ),
                "Sender/reply-to domain mismatch",
                2
            );

            // 3. Look-alike sender domain
            AddIndicator(
                indicators,
                ref score,
                IsLookAlikeDomain(senderDomain),
                "Look-alike sender domain",
                2
            );

            // 4. Shortened links
            AddIndicator(
                indicators,
                ref score,
                HasShortenedLink(combinedText),
                "Shortened link",
                2
            );

            // 5. Look-alike links
            AddIndicator(
                indicators,
                ref score,
                HasLookAlikeLink(combinedText),
                "Look-alike link",
                2
            );

            // 6. Password or payment requests
            AddIndicator(
                indicators,
                ref score,
                Regex.IsMatch(
                    combinedText,
                    @"\b(password|passcode|OTP|one-time code|login credentials|bank details|credit card|payment|wire transfer)\b",
                    RegexOptions.IgnoreCase
                ),
                "Requests for passwords or payment",
                2
            );

            // 7. Unexpected attachments
            AddIndicator(
                indicators,
                ref score,
                HasUnexpectedAttachment(combinedText),
                "Unexpected attachment",
                2
            );

            // 8. Generic greeting
            AddIndicator(
                indicators,
                ref score,
                Regex.IsMatch(
                    combinedText,
                    @"\b(dear customer|dear user|hello customer|dear account holder|valued customer)\b",
                    RegexOptions.IgnoreCase
                ),
                "Generic greeting",
                1
            );

            // Determine overall risk level
            string riskLevel;

            if (score >= HighRiskThreshold)
            {
                riskLevel = "High";
            }
            else if (score >= MediumRiskThreshold)
            {
                riskLevel = "Medium";
            }
            else
            {
                riskLevel = "Low";
            }

            // Medium and High are labeled Possible Phishing
            return new PhishingAnalysisResult
            {
                Score = score,
                RiskLevel = riskLevel,
                IsPossiblePhishing = score >= MediumRiskThreshold,
                Indicators = indicators
            };
        }

        // Adds an indicator and its corresponding points
        private static void AddIndicator(
            List<string> indicators,
            ref int score,
            bool detected,
            string name,
            int points)
        {
            if (!detected)
                return;

            indicators.Add(name);
            score += points;
        }

        // Extracts a specific email header (From, Reply-To)
        private static string? GetHeader(
            string email,
            string headerName)
        {
            if (string.IsNullOrWhiteSpace(email))
                return null;

            var match = Regex.Match(
                email,
                $@"^[ \t]*{Regex.Escape(headerName)}[ \t]*:[ \t]*(.+)$",
                RegexOptions.Multiline | RegexOptions.IgnoreCase
            );

            return match.Success
                ? match.Groups[1].Value.Trim()
                : null;
        }

        // Extracts the domain from an email address
        private static string? ExtractEmailDomain(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var match = Regex.Match(
                value,
                @"[A-Z0-9._%+-]+@(?<domain>[A-Z0-9.-]+\.[A-Z]{2,})",
                RegexOptions.IgnoreCase
            );

            return match.Success
                ? match.Groups["domain"].Value.ToLowerInvariant()
                : null;
        }

        // Checks if a domain contains known look-alike fragments
        private static bool IsLookAlikeDomain(string? domain)
        {
            if (string.IsNullOrWhiteSpace(domain))
                return false;

            foreach (string fragment in LookAlikeFragments)
            {
                if (domain.Contains(
                    fragment,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        // Checks whether a URL belongs to a known URL shortener
        private static bool HasShortenedLink(string text)
        {
            foreach (Match match in UrlPattern.Matches(text))
            {
                if (!TryGetUrl(match.Value, out Uri? uri) || uri == null)
                    continue;

                foreach (string host in ShortenedHosts)
                {
                    if (uri.Host.Equals(
                            host,
                            StringComparison.OrdinalIgnoreCase) ||
                        uri.Host.EndsWith(
                            "." + host,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Checks URLs for known look-alike domain fragments
        private static bool HasLookAlikeLink(string text)
        {
            foreach (Match match in UrlPattern.Matches(text))
            {
                if (!TryGetUrl(match.Value, out Uri? uri) || uri == null)
                    continue;

                if (IsLookAlikeDomain(uri.IdnHost))
                    return true;
            }

            return false;
        }

        // Identifies potentially dangerous attachment filenames
        private static bool HasUnexpectedAttachment(string text)
        {
            return Regex.IsMatch(
                text,
                @"\b(?:attachment|attached|please find attached|attached file)\b[\s\S]{0,100}\b[\w-]+\.(?:exe|scr|js|vbs|bat|cmd|iso|html|zip|rar|docm|xlsm)\b|\b[\w-]+\.(?:exe|scr|js|vbs|bat|cmd|iso|html|zip|rar|docm|xlsm)\b[\s\S]{0,50}\b(?:attached|attachment)\b",
                RegexOptions.IgnoreCase
            );
        }

        // Validates and extracts an HTTP/HTTPS URL.
        private static bool TryGetUrl(
            string value,
            out Uri? uri)
        {
            string cleaned = value.TrimEnd('.', ',', ';', ')', ']', '>');

            if (Uri.TryCreate(
                    cleaned,
                    UriKind.Absolute,
                    out Uri? parsed) &&
                (parsed.Scheme == Uri.UriSchemeHttp ||
                 parsed.Scheme == Uri.UriSchemeHttps))
            {
                uri = parsed;
                return true;
            }

            uri = null;
            return false;
        }
    }
}