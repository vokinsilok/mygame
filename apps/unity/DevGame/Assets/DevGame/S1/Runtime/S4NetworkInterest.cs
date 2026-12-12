using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Netcode;

namespace DevGame.S1
{
    // Только dedicated/main thread. Присутствие объекта не даёт права видеть закрытые NetworkVariables.
    public sealed class S4NetworkInterest
    {
        internal sealed class VisibilityFence
        {
            internal readonly Publication Publication;
            internal VisibilityFence(Publication publication){Publication=publication;}
            internal bool Allows(ulong client)=>Publication.Controller.CanPublish(Publication,client);
        }
        public sealed class Publication
        {
            internal S4NetworkInterest Controller;
            internal NetworkObject Object;
            internal NetworkObject.VisibilityDelegate PreviousVisibility, Visibility;
            internal bool Registered, Closed;
            internal VisibilityFence Fence;
            internal ulong ObjectId, Generation;
        }

        readonly NetworkManager network;
        readonly Guid world;
        readonly int thread;
        readonly S4InterestIndex index;
        readonly Action<string> diagnostic;
        readonly Dictionary<ulong, Publication> objects = new Dictionary<ulong, Publication>();
        readonly Dictionary<ulong, ulong> observers = new Dictionary<ulong, ulong>();
        readonly List<ulong> observerOrder = new List<ulong>();
        readonly S4InterestDelta delta = new S4InterestDelta();
        bool applying;

        public S4NetworkInterest(NetworkManager network, Guid world,
            Func<S4InterestObserver, S4InterestEntity, bool> authorize, Action<string> diagnostic = null)
        {
            this.network = network ?? throw new ArgumentNullException(nameof(network));
            this.world = world; this.diagnostic = diagnostic;
            thread = Thread.CurrentThread.ManagedThreadId;
            if (authorize == null) throw new ArgumentNullException(nameof(authorize));
            RequireServer();
            index = new S4InterestIndex(world, (observer, entity) =>
            {
                try
                {
                    if (!authorize(observer, entity) || !objects.TryGetValue(entity.ObjectId, out var publication) ||
                        !publication.Registered || publication.Closed) return false;
                    return publication.PreviousVisibility == null || publication.PreviousVisibility(observer.ClientId);
                }
                catch (Exception) { Report("S4_INTEREST_AUTHORIZATION_FAILED"); return false; }
            });
        }

        public int ObjectCount => objects.Count;
        public int ObserverCount => observers.Count;

        // Вызывать ДО Spawn/SpawnAsPlayerObject. Проверка запрещает публикацию неизвестного объекта.
        public Publication PrepareSpawn(NetworkObject value)
        {
            RequireMutation();
            if (value == null || value.IsSpawned) throw new InvalidOperationException("S4_INTEREST_PREPARE_UNSPAWNED");
            var previous = value.CheckObjectVisibility;
            if(previous?.Target is VisibilityFence old)
            {
                if(!ReferenceEquals(old.Publication.Controller,this)||!old.Publication.Closed)
                    throw new InvalidOperationException("S4_INTEREST_PREPARE_ACTIVE_FENCE");
                previous=old.Publication.PreviousVisibility;
            }
            var publication = new Publication { Controller = this, Object = value, PreviousVisibility = previous };
            publication.Fence=new VisibilityFence(publication);
            publication.Visibility = publication.Fence.Allows;
            value.SpawnWithObservers = false;
            value.CheckObjectVisibility = publication.Visibility;
            return publication;
        }

        // NetworkObjectId появляется при Spawn. До регистрации клиенты не могут получить объект.
        public void CompleteSpawn(Publication publication, ulong generation, string space,
            S4InterestPosition position, S4InterestPolicy policy, ulong? ownerClient = null, bool pinnedToOwner = false)
        {
            RequireMutation(); ValidateHandle(publication);
            var value = publication.Object;
            if (publication.Registered || !value.IsSpawned || generation == 0 ||
                !network.SpawnManager.SpawnedObjects.TryGetValue(value.NetworkObjectId, out var actual) || actual != value ||
                value.SpawnWithObservers || value.CheckObjectVisibility != publication.Visibility)
                throw new InvalidOperationException("S4_INTEREST_SPAWN_ORDER");
            ulong id = value.NetworkObjectId;
            if (objects.ContainsKey(id)) throw new InvalidOperationException("S4_INTEREST_OBJECT_REUSE");
            if (!index.UpsertEntity(new S4InterestEntity(world, id, generation, space, position, policy, ownerClient, pinnedToOwner)))
                throw new InvalidOperationException("S4_INTEREST_ENTITY_GENERATION");
            publication.ObjectId = id; publication.Generation = generation; publication.Registered = true;
            objects.Add(id, publication);
        }

        public void UpdateObject(Publication publication, string space, S4InterestPosition position,
            S4InterestPolicy policy, ulong? ownerClient = null, bool pinnedToOwner = false)
        {
            RequireMutation(); ValidateRegistered(publication);
            if (!publication.Object.IsSpawned || publication.Object.NetworkObjectId != publication.ObjectId ||
                publication.Object.CheckObjectVisibility != publication.Visibility)
                throw new InvalidOperationException("S4_INTEREST_LIFECYCLE");
            if (!index.UpsertEntity(new S4InterestEntity(world, publication.ObjectId, publication.Generation,
                space, position, policy, ownerClient, pinnedToOwner))) throw new InvalidOperationException("S4_INTEREST_ENTITY_GENERATION");
        }

        // Despawn сначала прекращает NGO-репликацию; затем удаляется индекс. Не скрывать живой объект снятием регистрации.
        public void AfterDespawn(Publication publication)
        {
            RequireMutation();
            if (publication == null || !ReferenceEquals(publication.Controller, this) || publication.Closed ||
                !publication.Registered || !objects.TryGetValue(publication.ObjectId, out var current) || !ReferenceEquals(current, publication))
                throw new InvalidOperationException("S4_INTEREST_UNREGISTERED");
            if (publication.Object != null && publication.Object.IsSpawned) throw new InvalidOperationException("S4_INTEREST_DESPAWN_FIRST");
            index.RemoveEntity(publication.ObjectId, publication.Generation);
            objects.Remove(publication.ObjectId); publication.Registered = false; publication.Closed = true;
        }

        public void AbortUnspawned(Publication publication)
        {
            RequireMutation(); ValidateHandle(publication);
            if (publication.Registered || publication.Object != null && publication.Object.IsSpawned)
                throw new InvalidOperationException("S4_INTEREST_ABORT_SPAWNED");
            publication.Closed = true;
            // Оставляем fail-closed delegate: случайный повторный Spawn не становится broadcast.
        }

        // Поколение выдаёт сервер admission; клиент не выбирает clientId, generation, пространство или радиусы.
        public void UpdateObserver(ulong clientId, ulong generation, string space, S4InterestPosition position,
            double enterRadius, double exitRadius)
        {
            RequireMutation();
            if (clientId == NetworkManager.ServerClientId || !network.ConnectedClients.ContainsKey(clientId))
                throw new InvalidOperationException("S4_INTEREST_OBSERVER_CONNECTION");
            if (!index.UpsertObserver(new S4InterestObserver(world, clientId, generation, space, position, enterRadius, exitRadius)))
                throw new InvalidOperationException("S4_INTEREST_OBSERVER_GENERATION");
            observers[clientId] = generation;
        }

        public void ForgetDisconnected(ulong clientId, ulong generation)
        {
            RequireMutation();
            if (!observers.TryGetValue(clientId, out var current) || current != generation) return;
            if (network.ConnectedClients.ContainsKey(clientId)) throw new InvalidOperationException("S4_INTEREST_DISCONNECT_FIRST");
            observers.Remove(clientId); index.RemoveObserver(clientId, generation);
        }

        public void RefreshAll()
        {
            RequireMutation();
            observerOrder.Clear(); foreach (ulong client in observers.Keys) observerOrder.Add(client);
            observerOrder.Sort(); applying = true;
            try { foreach (ulong client in observerOrder) Apply(client); }
            finally { applying = false; observerOrder.Clear(); }
        }

        // Вызывать синхронно при отзыве прав ДО дальнейшей отправки проекций.
        public void AuthorizationChanged()
        {
            RequireMutation(); index.AuthorizationChanged(); RefreshAll();
        }

        bool CanPublish(Publication publication, ulong client)
        {
            // NGO может вызвать callback во время Spawn, когда ID ещё не зарегистрирован.
            if (Thread.CurrentThread.ManagedThreadId != thread || publication.Closed || !publication.Registered ||
                !network.IsServer || !network.IsListening || !network.ConnectedClients.ContainsKey(client) ||
                !objects.TryGetValue(publication.ObjectId, out var current) || !ReferenceEquals(current, publication)) return false;
            try
            {
                return index.CanObserveNow(client, publication.ObjectId);
            }
            catch (Exception) { Report("S4_INTEREST_VISIBILITY_FAILED"); return false; }
        }

        void Apply(ulong client)
        {
            if (!observers.TryGetValue(client, out var generation)) return;
            if (!network.ConnectedClients.ContainsKey(client))
            { observers.Remove(client); index.RemoveObserver(client, generation); return; }
            try
            {
                if (!index.BuildDelta(client, delta)) return;
                foreach (ulong id in delta.Hide)
                {
                    if (!objects.TryGetValue(id, out var publication)) continue; // Уже despawn: NGO отправил destroy.
                    var value = publication.Object;
                    if (value == null || !value.IsSpawned) throw new InvalidOperationException("S4_INTEREST_MISSING_DESPAWN");
                    if (value.IsNetworkVisibleTo(client)) value.NetworkHide(client);
                    if (value.IsNetworkVisibleTo(client)) throw new InvalidOperationException("S4_INTEREST_HIDE_NOT_APPLIED");
                }
                foreach (ulong id in delta.Show)
                {
                    if (!objects.TryGetValue(id, out var publication) || publication.Object == null || !publication.Object.IsSpawned)
                        throw new InvalidOperationException("S4_INTEREST_MISSING_SPAWN");
                    var value = publication.Object;
                    if (!CanPublish(publication, client)) throw new InvalidOperationException("S4_INTEREST_ADMISSION_CHANGED");
                    if (!value.IsNetworkVisibleTo(client)) value.NetworkShow(client);
                    // В NGO отказ может вернуть управление без exception: проверяем server observer set.
                    if (!value.IsNetworkVisibleTo(client)) throw new InvalidOperationException("S4_INTEREST_SHOW_NOT_APPLIED");
                }
                index.CommitDelta(client, generation, delta.Token);
            }
            catch (Exception)
            {
                index.CancelDelta(client); observers.Remove(client); index.RemoveObserver(client, generation);
                // Частично применённую приватность нельзя объявлять успешной или оставлять до очередного тика.
                try { network.DisconnectClient(client, "S4_INTEREST_RESYNCHRONIZATION_REQUIRED"); }
                finally { Report("S4_INTEREST_PEER_DISCONNECTED"); }
            }
        }

        void RequireServer()
        {
            if (Thread.CurrentThread.ManagedThreadId != thread || !network.IsListening || !network.IsServer || network.IsClient)
                throw new InvalidOperationException("S4_INTEREST_DEDICATED_REQUIRED");
        }
        void RequireMutation() { RequireServer(); if (applying) throw new InvalidOperationException("S4_INTEREST_REENTRANT_MUTATION"); }
        void ValidateHandle(Publication value)
        {
            if (value == null || !ReferenceEquals(value.Controller, this) || value.Closed || value.Object == null)
                throw new InvalidOperationException("S4_INTEREST_PUBLICATION_HANDLE");
        }
        void ValidateRegistered(Publication value)
        {
            ValidateHandle(value);
            if (!value.Registered || !objects.TryGetValue(value.ObjectId, out var actual) || !ReferenceEquals(value, actual))
                throw new InvalidOperationException("S4_INTEREST_UNREGISTERED");
        }
        void Report(string code) { try { diagnostic?.Invoke(code); } catch (Exception) { } }
    }
}
