using System;
using System.Text;
using UnityEngine.Networking;

namespace Dvoroviki.ReceiptPrototype.Client
{
    public sealed class ReceiptHttpTransport
    {
        private const string ProfileHeader = "X-Dvoroviki-Test-Profile";
        private readonly string origin;

        public ReceiptHttpTransport(string origin, int expectedPort)
        {
            if (expectedPort <= 0 || expectedPort > 65535 ||
                !Uri.TryCreate(origin, UriKind.Absolute, out Uri parsed) ||
                parsed.Scheme != Uri.UriSchemeHttp || parsed.Host != "127.0.0.1" ||
                parsed.Port != expectedPort || parsed.AbsolutePath != "/" ||
                !string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment) ||
                !string.IsNullOrEmpty(parsed.UserInfo))
                throw new InvalidOperationException("Only the captured INTERNAL loopback origin is allowed.");
            this.origin = parsed.GetLeftPart(UriPartial.Authority);
        }

        public UnityWebRequest CreateRequest(Guid profileId, string method, string route, string json)
        {
            if (profileId != ReceiptDelivery.ProfileA && profileId != ReceiptDelivery.ProfileB)
                throw new InvalidOperationException("Only synthetic profile scope is supported.");
            ValidateRoute(profileId, method, route, json);
            var request = new UnityWebRequest(origin + route, method)
            {
                timeout = 8,
                redirectLimit = 0,
                downloadHandler = new DownloadHandlerBuffer()
            };
            if (method == "POST")
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            }
            request.SetRequestHeader(ProfileHeader, profileId.ToString("D"));
            return request;
        }

        private static void ValidateRoute(Guid profileId, string method, string route, string json)
        {
            if (string.IsNullOrEmpty(route) || route[0] != '/' || route.Contains("?") ||
                route.Contains("#") || route.Contains("..") || route.Contains("//"))
                throw new InvalidOperationException("Request route is not in the INTERNAL API allowlist.");
            if (method == "POST" && !string.IsNullOrWhiteSpace(json) &&
                (route == "/v1/tickets" || route == "/v1/completions")) return;
            if (method == "GET" && json == null)
            {
                if (route == "/v1/profiles/" + profileId.ToString("D") + "/state") return;
                const string prefix = "/v1/receipts/";
                if (route.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string idText = route.Substring(prefix.Length);
                    if (Guid.TryParse(idText, out Guid id) && id != Guid.Empty &&
                        idText == id.ToString("D")) return;
                }
            }
            throw new InvalidOperationException("Request method or route is not supported.");
        }
    }
}
