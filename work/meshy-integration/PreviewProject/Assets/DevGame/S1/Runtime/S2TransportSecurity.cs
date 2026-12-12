using System;
using System.Text;
using UnityEngine;
using Unity.Netcode.Transports.UTP;

namespace DevGame.S1
{
    public static class S2TransportSecurity
    {
        public const string ExpectedServerName = "devgame-world-s2.local";

        public static void ConfigureClient(UnityTransport transport)
        {
            if (transport == null) throw new ArgumentNullException(nameof(transport));
            var asset = Resources.Load<TextAsset>("DevGameS2CA");
            var ca = asset == null ? null : asset.text;
            RequirePem(ca, "CERTIFICATE", "Отсутствует доверенный сертификат игрового мира.");
            transport.UseWebSockets = false;
            transport.UseEncryption = true;
            transport.SetClientSecrets(ExpectedServerName, ca);
        }

        private static void RequirePem(string value, string label, string message)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                !value.Contains("-----BEGIN " + label + "-----") ||
                !value.Contains("-----END " + label + "-----"))
                throw new InvalidOperationException(message);
        }

#if UNITY_SERVER || UNITY_EDITOR
        public const string CertificateEnvironment = "DEVGAME_S2_TLS_CERTIFICATE_BASE64";
        public const string PrivateKeyEnvironment = "DEVGAME_S2_TLS_PRIVATE_KEY_BASE64";

        public static void ConfigureServer(UnityTransport transport)
        {
            if (transport == null) throw new ArgumentNullException(nameof(transport));
            var certificate = ReadSecret(CertificateEnvironment);
            var privateKey = ReadSecret(PrivateKeyEnvironment);
            RequirePem(certificate, "CERTIFICATE", "Не настроен сертификат игрового сервера.");
            RequirePem(privateKey, "PRIVATE KEY", "Не настроен закрытый ключ игрового сервера.");
            transport.UseWebSockets = false;
            transport.UseEncryption = true;
            transport.SetServerSecrets(certificate, privateKey);
        }

        private static string ReadSecret(string name)
        {
            var encoded = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(encoded))
                throw new InvalidOperationException("Не настроен параметр защищённого транспорта: " + name);
            try { return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(encoded)); }
            catch (Exception error) when (error is FormatException || error is DecoderFallbackException)
            {
                throw new InvalidOperationException("Некорректное кодирование параметра защищённого транспорта: " + name);
            }
        }
#endif
    }
}
