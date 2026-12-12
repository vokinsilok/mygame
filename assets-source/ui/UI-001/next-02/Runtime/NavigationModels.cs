using System;
using UnityEngine;

namespace DevGame.Presentation
{
    public enum MapMarkerKind { Place, PersonalNote, GroupMark, GroupMember }
    [Serializable] public sealed class MapMarkerSnapshot
    {
        public string Id = "", Caption = "", PublicId = "";
        public MapMarkerKind Kind;
        public float X, Z;
        public bool Destination;
        public UiPermissionSnapshot Save = new UiPermissionSnapshot(), Delete = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class MapRoadSnapshot
    {
        public Vector2[] Points = Array.Empty<Vector2>(); // x,z, только согласованная открытая география.
    }
    [Serializable] public sealed class NavigationSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "", GroupScope = "", PositionStatus = "";
        public bool HasMore, GroupAccess, PositionsFresh, HasOwnPosition, MiniMapVisible = true;
        public float MinX, MaxX, MinZ, MaxZ, OwnX, OwnZ;
        // Адаптер задаёт допустимый срок свежести по локальным монотонным часам, не переводит unix в UI самостоятельно.
        public float PositionsValidUntilUnscaledTime;
        public MapMarkerSnapshot[] Markers = Array.Empty<MapMarkerSnapshot>();
        public MapRoadSnapshot[] Roads = Array.Empty<MapRoadSnapshot>();
        public UiPermissionSnapshot SavePersonal = new UiPermissionSnapshot(), SaveGroup = new UiPermissionSnapshot();
    }
    public readonly struct CompassTargetSelection
    {
        public readonly string Id, Caption, GroupScope;
        public readonly MapMarkerKind Kind;
        public readonly float X, Z;
        public CompassTargetSelection(MapMarkerSnapshot marker, string scope)
        { Id = marker.Id; Caption = marker.Caption; GroupScope = scope; Kind = marker.Kind; X = marker.X; Z = marker.Z; }
    }
    public enum NavigationIntentKind { SavePersonalNote, DeletePersonalNote, SaveGroupMark, DeleteGroupMark }
    public readonly struct NavigationIntent
    {
        public readonly long LocalRequestId;
        public readonly NavigationIntentKind Kind;
        public readonly string Revision, MarkId, Text, GroupScope;
        public readonly float X, Z;
        public readonly bool Destination;
        public NavigationIntent(long id, NavigationIntentKind kind, string revision, string markId, string text, float x, float z, bool destination, string scope)
        { LocalRequestId = id; Kind = kind; Revision = revision; MarkId = markId; Text = text; X = x; Z = z; Destination = destination; GroupScope = scope; }
    }
    [Serializable] public sealed class ContactSnapshot
    {
        public string PublicId = "", Callsign = "";
        public UiPermissionSnapshot Remove = new UiPermissionSnapshot(), Accept = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class ContactsSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "";
        public bool HasMore;
        public ContactSnapshot[] Contacts = Array.Empty<ContactSnapshot>(), Requests = Array.Empty<ContactSnapshot>();
        public UiPermissionSnapshot RequestContact = new UiPermissionSnapshot();
    }
    public enum ContactIntentKind { RequestContact, AcceptContact, RemoveContact }
    public readonly struct ContactIntent
    {
        public readonly long LocalRequestId;
        public readonly ContactIntentKind Kind;
        public readonly string Revision, RecipientPublicId;
        public ContactIntent(long id, ContactIntentKind kind, string revision, string recipient)
        { LocalRequestId = id; Kind = kind; Revision = revision; RecipientPublicId = recipient; }
    }
}
