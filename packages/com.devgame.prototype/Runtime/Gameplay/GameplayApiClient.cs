using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace DevGame.Prototype.Gameplay
{
    public sealed class ApiResult<T> where T : class
    {
        public T Value;
        public string Code;
        public long Status;
        public bool Success => Value != null;
        public bool UnknownOutcome;
    }

    public sealed class GameplayApiClient
    {
        private const int MaximumConcurrent = 4;
        private const double DeadlineSeconds = 5;
        private const int MaximumRetries = 2;
        private readonly string baseUrl;
        private readonly string credential;
        private int active;
        public bool Cancelled { get; set; }
        public string ServerPath => "/v1/servers/prototype-zone";

        public GameplayApiClient(string url, string token)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || !uri.IsLoopback ||
                uri.Scheme != "http" || !string.IsNullOrEmpty(uri.UserInfo) || token == null || token.Length < 32 ||
                token.Contains("\r") || token.Contains("\n"))
                throw new ArgumentException("PROTO_API_CONFIGURATION_INVALID");
            baseUrl = url.TrimEnd('/');
            credential = token;
        }

        public IEnumerator Send<T>(string method, string path, object payload, Action<ApiResult<T>> complete,
            Func<bool> canDispatch = null) where T : class
        {
            string body = payload == null ? null : JsonUtility.ToJson(payload);
            byte[] encoded = body == null ? null : Encoding.UTF8.GetBytes(body);
            double queued = Time.realtimeSinceStartupAsDouble;
            while (active >= MaximumConcurrent && !Cancelled && Time.realtimeSinceStartupAsDouble - queued < DeadlineSeconds)
            {
                if (canDispatch != null && !canDispatch())
                { complete(new ApiResult<T> { Code = "PROTO_AUTHORITY_REVOKED" }); yield break; }
                yield return null;
            }
            if (Cancelled || active >= MaximumConcurrent)
            {
                complete(new ApiResult<T> { Code = "PROTO_API_QUEUE_TIMEOUT" });
                yield break;
            }
            active++;
            try
            {
                for (int attempt = 0; attempt <= MaximumRetries; attempt++)
                {
                    if (Cancelled) { complete(new ApiResult<T> { Code = "PROTO_API_CANCELLED", UnknownOutcome = attempt > 0 }); yield break; }
                    if (canDispatch != null && !canDispatch())
                    { complete(new ApiResult<T> { Code = "PROTO_AUTHORITY_REVOKED", UnknownOutcome = attempt > 0 }); yield break; }
                    using (var request = new UnityWebRequest(baseUrl + path, method))
                    {
                        request.downloadHandler = new DownloadHandlerBuffer();
                        request.redirectLimit = 0;
                        if (encoded != null)
                        {
                            request.uploadHandler = new UploadHandlerRaw(encoded);
                            request.SetRequestHeader("Content-Type", "application/json");
                        }
                        request.SetRequestHeader("Authorization", "Bearer " + credential);
                        request.timeout = (int)DeadlineSeconds;
                        UnityWebRequestAsyncOperation operation = request.SendWebRequest();
                        double began = Time.realtimeSinceStartupAsDouble;
                        while (!operation.isDone && !Cancelled && Time.realtimeSinceStartupAsDouble - began < DeadlineSeconds)
                            yield return null;
                        if (!operation.isDone) request.Abort();
                        byte[] responseBytes = request.downloadHandler.data;
                        bool oversized = responseBytes != null && responseBytes.Length > 524288;
                        string response = oversized ? string.Empty : request.downloadHandler.text ?? string.Empty;
                        T value = null;
                        bool transportComplete = operation.isDone && request.result == UnityWebRequest.Result.Success;
                        if (request.responseCode == 200 && !Cancelled && transportComplete && !oversized)
                        {
                            GameplayJson.TryRead(response, out value);
                        }
                        if (value != null)
                        {
                            complete(new ApiResult<T> { Value = value, Status = 200 });
                            yield break;
                        }
                        ErrorDto error = null;
                        if (response.Length <= 4096) GameplayJson.TryRead(response, out error);
                        string code = oversized ? "PROTO_API_RESPONSE_TOO_LARGE" : request.responseCode == 200
                            ? "PROTO_API_INVALID_RESPONSE" : SafeCode(error?.error?.code);
                        bool responseComplete = operation.isDone && (request.result == UnityWebRequest.Result.Success ||
                            request.result == UnityWebRequest.Result.ProtocolError);
                        bool verifiedRejection = !Cancelled && responseComplete && !oversized &&
                            !string.IsNullOrEmpty(error?.error?.message) && ApiResponsePolicy.IsVerifiedRejection(request.responseCode, code);
                        // Только известный доменный отказ подтверждает отсутствие mutation; любой иной ответ мог скрыть commit.
                        if (!verifiedRejection && !Cancelled && attempt < MaximumRetries) { yield return null; continue; }
                        if (!verifiedRejection && ApiResponsePolicy.IsVerifiedRejection(request.responseCode, code))
                            code = "PROTO_API_INVALID_RESPONSE";
                        complete(new ApiResult<T> { Status = request.responseCode, Code = code,
                            UnknownOutcome = ApiResponsePolicy.IsUnknownMutation(method, request.responseCode, code, false, Cancelled, responseComplete) });
                        yield break;
                    }
                }
            }
            finally { active--; }
        }

        private static string SafeCode(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64) return "PROTO_API_UNAVAILABLE";
            foreach (char character in value)
                if (character != '_' && (character < 'A' || character > 'Z') && (character < '0' || character > '9'))
                    return "PROTO_API_UNAVAILABLE";
            return value;
        }
    }
}
