using System;
using System.Threading.Tasks;
using UnityEngine;

namespace DevGame.S2.Communication
{
    public enum S2TextChannel : byte { Local=0, Server=1, Private=2, Squad=3, Faction=4, Anonymous=5, Formation=6 }
    public enum S2SpeechMode : byte { Whisper, Normal, Shout }
    public struct S2Radio
    {
        public bool Active, Working;
        public int FrequencyKhz;
        public float Radius, Battery;
        public bool Available => Active && Working && Battery > 0 && Radius > 0 && FrequencyKhz >= 30000 && FrequencyKhz <= 80000 && FrequencyKhz % 10 == 0;
    }
    public struct S2Peer
    {
        public Vector3 Position;
        public string PublicId, Callsign;
        public bool Conscious;
        public S2Radio Radio;
    }
    public interface IS2CommunicationAuthority
    {
        bool IsAllowed(ulong clientId);
        bool TryGetPeer(ulong clientId, out S2Peer peer);
        bool SharesChannel(ulong sender, ulong recipient, S2TextChannel channel);
        void OnRadioTransmit(ulong clientId, bool transmitting);
    }
    // Дополнительный контракт S3; прежние authority/mocks остаются совместимыми.
    public interface IS2FormationPublicationAuthority
    {
        bool TryGetFormationPublisher(ulong clientId, out string formationName);
        // Scope — собственные session_id:generation, stamp — непрозрачное текущее членство.
        bool TryGetGroupChannelContext(ulong clientId, S2TextChannel channel,
            out string server, out string scope, out string stamp);
    }
    public sealed class S2TextMessage
    {
        public S2TextChannel Channel;
        public string PublicId, Callsign, Text, AnonymousReference;
    }
    public sealed class S2OfflineMessage
    {
        public string MessageId, SenderPublicId, SenderCallsign, RecipientPublicId, Text;
        public DateTime CreatedUtc;
    }
    // Хранилище обязано дедуплицировать MessageId, ограничивать 1000/адресата и TTL 30 суток.
    // Ответ true означает устойчивую запись; только после него отправителю приходит подтверждение.
    public delegate Task<bool> S2StoreOfflineMessage(S2OfflineMessage message);
}
