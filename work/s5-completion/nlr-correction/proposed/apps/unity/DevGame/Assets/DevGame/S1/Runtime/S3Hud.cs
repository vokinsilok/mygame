using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1
{
    // Представление серверной проекции. Ни права, ни цены, ни игровые координаты
    // персонажа не вычисляются из полей формы и не становятся авторитетными на клиенте.
    public sealed class S3Hud : MonoBehaviour
    {
        public S1Game Game;
        public bool BlocksControl=>Rows("warnings").Any(w=>B(w,"blocks"));
        public string LastMessage {get;private set;}="Получаем сведения о мире…";
        public JToken ReadSection(string key)=>key=="documents"?receivedDocuments.DeepClone():view[key]?.DeepClone();
        public event Action<JObject> ResponseReceived;
        NetworkManager network;
        string serverId="";
        JObject view=new JObject(),transferQuote,tradeQuote,serviceQuote;
        readonly JArray receivedDocuments=new JArray();
        readonly Queue<string> receivedDocumentTokens=new Queue<string>();
        JObject ownerProfile;
        string ownerProfileScope="";
        S1Player privateOwner;
        string privateOwnerPublicId="",navigationScope="",documentsRecipient="",clientProjectionContext=Guid.NewGuid().ToString("N");
        long navigationEpoch;
        double ownerMapUnix;
        float ownerMapSample;
        Vector4 drawingMapBounds;
        JObject dataEditConfirmation;
        List<string> dataEditChanges;
        string dataEditAction="",dataEditTitle="",editCatalogId="",editQuestId="",editObjectiveId="",catalogEditorStamp="",questEditorStamp="",objectiveEditorStamp="";
        Guid dataEditOperation;
        int catalogPricingMode;
        Guid serviceConfirmationOperation;
        bool focusServiceConfirmation;
        sealed class Pending
        {
            public Guid Operation;
            public string Action,Wire;
            public JObject Args;
            public float Sent;
            public bool Warning;
        }
        Pending pending;
        readonly Dictionary<Guid,Pending> deliveries=new Dictionary<Guid,Pending>();
        readonly HashSet<string> paintedWarnings=new HashSet<string>(StringComparer.Ordinal);
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
        // Readonly QA-наблюдение существует с создания HUD, до Attach probe и первого OnGUI.
        // Оно не участвует в paintedWarnings/delivery и не меняет focus guard.
        sealed class WarningPaintDiagnostic
        {
            public string Key,Lot,Token,Graphics;
            public int Kind,FirstFrame,LastFrame;
            public double FirstUtc,LastUtc;
            public long Repaints;
            public bool Blocks;
        }
        readonly List<WarningPaintDiagnostic> diagnosticWarningPaints=new List<WarningPaintDiagnostic>(32);
        readonly string diagnosticPaintInstance=Guid.NewGuid().ToString("N");
        int diagnosticPaintEpoch,diagnosticPaintDropped,diagnosticPaintErrors,diagnosticPaintCreatedFrame=-1;
        double diagnosticPaintCreatedUtc;
        long diagnosticPaintEvents;
        public event Action<string,int> DiagnosticWarningFirstRepaint;
        void Awake(){diagnosticPaintCreatedFrame=Time.frameCount;diagnosticPaintCreatedUtc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d;}
        void ResetDiagnosticWarningPaints()
        {diagnosticPaintEpoch++;diagnosticWarningPaints.Clear();diagnosticPaintEvents=0;diagnosticPaintDropped=0;diagnosticPaintErrors=0;}
        void ObserveDiagnosticWarningRepaint(JToken warning)
        {
            try
            {
                if(Event.current==null||Event.current.type!=EventType.Repaint||!Application.isFocused)return;
                string key=WarningKey(warning);int frame=Time.frameCount;
                double utc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d;
                var row=diagnosticWarningPaints.FirstOrDefault(p=>p.Key==key);bool first=row==null;
                if(first)
                {
                    if(diagnosticWarningPaints.Count==32){diagnosticWarningPaints.RemoveAt(0);diagnosticPaintDropped++;}
                    row=new WarningPaintDiagnostic{Key=key,Lot=S(warning,"lot"),Kind=I(warning,"kind"),Token=S(warning,"token"),
                        Blocks=B(warning,"blocks"),FirstFrame=frame,FirstUtc=utc};diagnosticWarningPaints.Add(row);
                }
                row.LastFrame=frame;row.LastUtc=utc;row.Graphics=SystemInfo.graphicsDeviceType.ToString();row.Repaints++;diagnosticPaintEvents++;
                if(first)DiagnosticWarningFirstRepaint?.Invoke(key,frame);
            }
            catch(Exception){diagnosticPaintErrors++;} // Диагностика не прерывает настоящую доставку.
        }
        public JObject ReadDiagnosticWarningPaints()
        {
            return new JObject{["instance"]=diagnosticPaintInstance,["binding_epoch"]=diagnosticPaintEpoch,["server_id"]=serverId,
                ["observing_since_hud_awake"]=diagnosticPaintCreatedFrame>=0,["created_frame"]=diagnosticPaintCreatedFrame,
                ["created_unix_seconds"]=diagnosticPaintCreatedUtc,["history_limit"]=32,["history_count"]=diagnosticWarningPaints.Count,
                ["history_dropped"]=diagnosticPaintDropped,["trace_errors"]=diagnosticPaintErrors,["total_actual_repaints"]=diagnosticPaintEvents,
                ["entries"]=new JArray(diagnosticWarningPaints.Select(p=>new JObject{
                    ["warning_key"]=p.Key,["lot"]=p.Lot,["kind"]=p.Kind,["token"]=p.Token,["blocks"]=p.Blocks,
                    ["actualRepaint"]=true,["focused_at_repaint"]=true,["graphics_device"]=p.Graphics,
                    ["first_frame"]=p.FirstFrame,["last_frame"]=p.LastFrame,["first_unix_seconds"]=p.FirstUtc,
                    ["last_unix_seconds"]=p.LastUtc,["repaint_events"]=p.Repaints}))};
        }
#endif
        readonly Dictionary<string,string> inputs=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,bool> folds=new Dictionary<string,bool>(StringComparer.Ordinal);
        readonly Dictionary<string,bool> checks=new Dictionary<string,bool>(StringComparer.Ordinal);
        readonly Dictionary<string,Vector2> scrolls=new Dictionary<string,Vector2>(StringComparer.Ordinal);
        int tab,auctionMode,auctionDuration=1,groupKind,recruitment,rankPermissions,worldPermissions;
        string adminLotId="",traderId="",catalogId="",saleItem="",auctionItem="",questItem="",depositItem="",lotId="",runId="",groupId="",rankId="",bunkerId="",equipmentId="",containerId="",storedItem="",pointId="storage-main",destinationId="",adminKey="";
        JObject anonymousAuthor,corpseScopePage,nlrRestrictionPage;
        string unresolvedCorpse="",resolvedCorpseRoom="";
        string tradeAction="",quoteTrader="",quoteCatalog="",quoteItem="";
        int quoteQuantity;
        float nextView,nextSend;
        bool loaded,miniMap=true,creatingRank;
        GUIStyle heading,small,body;
        static readonly string[] Tabs={"Банк","Торговля","Аукцион","Задания","Группа","Хранение","Карта","Управление"};
        static readonly string[] EquipmentNames={"Шкаф","Торговец","Оператор заданий","Аукционист","Ремонтный стол","Проводник"};
        static readonly string[] EquipmentKinds={"Cupboard","Trader","QuestOperator","Auction","RepairTable","Guide"};
        static readonly int[] GroupBits={1,2,4,8,16,32,64,128,256,512,1024,2048,4096};
        static readonly string[] GroupRights={"Участники и приглашения","Заявки на вступление","Управление рангами","Оплата групповых услуг","Снятие из казны","Групповой склад","Публикации","Метки карты","Групповые задания","Нападения","Союзы","Точки появления","Управление оплатой торговли"};
        static readonly int[] WorldBits={1,2,4,8,16,32};
        static readonly string[] WorldRights={"Модерация","Экономика","Мир","Контент","Просмотр аудита","Управление локальными правами"};
        static readonly HashSet<string> PaidStorageCommands=new HashSet<string>(StringComparer.Ordinal){"BuyPersonalBunker","RenewRent","UpgradeBunker","BuyEquipment","RenewEquipment","ExpandCupboard","Travel"};
        sealed class DataField
        {
            public string Key,Label;public decimal Minimum,Maximum;public bool Integer;
            public DataField(string key,string label,decimal minimum,decimal maximum,bool integer){Key=key;Label=label;Minimum=minimum;Maximum=maximum;Integer=integer;}
        }
        static readonly DataField[] CatalogFields={
            new DataField("sellMinimum","Минимальная цена продажи NPC, ₽",0,int.MaxValue,false),new DataField("sellMaximum","Максимальная цена продажи NPC, ₽",0,int.MaxValue,false),
            new DataField("buyMinimum","Минимальная цена выкупа NPC, ₽",0,int.MaxValue,false),new DataField("buyMaximum","Максимальная цена выкупа NPC, ₽",0,int.MaxValue,false),
            new DataField("physicalMinimum","Нижняя граница физического запаса",0,1000000,true),new DataField("target","Целевой запас",1,1000000,true),new DataField("physicalMaximum","Верхняя граница физического запаса",1,1000000,true),
            new DataField("priceMinimumStock","Нижний порог запаса для цены",0,1000000,true),new DataField("priceMaximumStock","Верхний порог запаса для цены",1,1000000,true)};
        static readonly DataField[] QuestFields={new DataField("minimumLevel","Минимальный уровень персонажа",1,50,true),new DataField("rewardMoney","Денежная награда, ₽",0,int.MaxValue,true),new DataField("rewardXp","Награда общим опытом",0,S3ProgressRules.MaximumGeneralXp,true)};

        public void Bind(NetworkManager value,string boundServerId)
        {
            if(network!=null&&network.CustomMessagingManager!=null)network.CustomMessagingManager.UnregisterNamedMessageHandler("s3-result");
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
            ResetDiagnosticWarningPaints();
#endif
            network=value;serverId=boundServerId??"";view=new JObject();anonymousAuthor=null;corpseScopePage=null;nlrRestrictionPage=null;unresolvedCorpse=resolvedCorpseRoom="";loaded=false;pending=null;deliveries.Clear();paintedWarnings.Clear();transferQuote=null;tradeQuote=null;ClearServiceQuote();ClearDataEditConfirmation();catalogEditorStamp="";questEditorStamp="";objectiveEditorStamp="";nextView=0;
            ClearS3PrivateViews();privateOwner=null;privateOwnerPublicId="";
            if(network==null||network.CustomMessagingManager==null||string.IsNullOrEmpty(serverId))return;
            network.CustomMessagingManager.RegisterNamedMessageHandler("s3-result",(sender,reader)=>{
                if(sender!=NetworkManager.ServerClientId||reader.Length-reader.Position>512000)return;
                try{reader.ReadValueSafe(out string json);Receive(json);}catch(Exception){LastMessage="Не удалось прочитать ответ мира. Обновите сведения.";}
            });
        }
        void OnDestroy(){if(network!=null&&network.CustomMessagingManager!=null)network.CustomMessagingManager.UnregisterNamedMessageHandler("s3-result");}
        // Отмена только своего local retry; уже принятая миром операция не откатывается.
        // Mandatory warning deliveries и pending другого экрана сохраняются.
        public void CancelRequest(Guid exactOperation)
        {
            if (exactOperation != Guid.Empty && pending != null && pending.Operation == exactOperation) pending = null;
        }
        // Binding — часть immutable wire, args по-прежнему содержат только настоящий carcass UID.
        public bool RequestPopulation(string action, Guid carcass, Guid operation, string intentBody, string intentAdmission)
        {
            ObserveS3PrivateOwner();
            if(operation==Guid.Empty||carcass==Guid.Empty||!(action=="population-harvest-begin"||action=="population-harvest-cancel"||action=="population-harvest-complete")
                ||!Guid.TryParse(intentBody,out var body)||body==Guid.Empty||string.IsNullOrEmpty(intentAdmission)||intentAdmission.Length>120||BlocksControl)return false;
            var args=new JObject{["carcass"]=carcass.ToString("D")};
            var next=Make(action,args,operation,false);var wire=JObject.Parse(next.Wire);
            wire["populationBody"]=intentBody;wire["populationAdmission"]=intentAdmission;next.Wire=wire.ToString(Formatting.None);
            if(pending!=null)
            {
                if(pending.Operation!=operation||pending.Wire!=next.Wire)return false;
                pending.Sent=0;return true;
            }
            pending=next;return true;
        }
        float nextPopulationHold;
        // Ephemeral heartbeat не занимает/не заменяет pending и не меняет nextSend/view/deliveries.
        public bool SendPopulationHold(Guid carcass, S1Player expectedOwner, string admission, string body)
        {
            var owner=Game?.LocalPlayer;
            if(carcass==Guid.Empty||owner==null||owner!=expectedOwner||!owner.IsOwner||!owner.IsSpawned||owner.Avatar==null||!owner.Avatar.Ready.Value||owner.Avatar.Health.Value<=0
                ||owner.Life.Value!=(int)S2LifeState.Conscious||owner.Sleeping.Value||owner.ArrivalSelectionAllowed.Value||owner.S3ControlBlocked.Value||BlocksControl
                ||Game.S3ClientAdmissionScope!=admission||owner.PopulationOwner.Value.Admission.ToString()!=admission||owner.PopulationOwner.Value.Body.ToString()!=body
                ||network==null||network!=Game.Network||!network.IsConnectedClient||network.CustomMessagingManager==null||Time.unscaledTime<nextPopulationHold)return false;
            nextPopulationHold=Time.unscaledTime+.2f;
            try
            {
                var request=Make("population-harvest-hold",new JObject{["carcass"]=carcass.ToString("D")},Guid.NewGuid(),false);
                int size=Encoding.UTF8.GetByteCount(request.Wire)*2+32;
                using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(request.Wire);network.CustomMessagingManager.SendNamedMessage("s3-command",NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}
                return true;
            }
            catch(Exception){return false;}
        }
        public void Request(string action,JObject args,Guid? operation=null)
        {
            ObserveS3PrivateOwner();
            if(string.IsNullOrEmpty(action)||action.Length>64){LastMessage="Не удалось определить действие.";return;}
            args=args??new JObject();
            if(action=="view")
            {
                if(pending!=null||deliveries.Count>0||Time.unscaledTime<nextSend)return;
                args=(JObject)args.DeepClone();args["clientContext"]=clientProjectionContext;
                Send(Make(action,args,operation??Guid.NewGuid(),false));nextView=Time.unscaledTime+5;return;
            }
            if(action=="show-documents"){args=(JObject)args.DeepClone();args["clientContext"]=clientProjectionContext;}
            if(BlocksControl&&action!="warning-delivered"){LastMessage="Сначала дождитесь сохранения доставки предупреждения.";return;}
            if(IsPaidService(action,args)&&S(args,"token").Length==0)
            {
                args=new JObject{["action"]=action,["params"]=args.DeepClone()};action="service-quote";
            }
            if(pending!=null)
            {
                if(pending.Action==action&&JToken.DeepEquals(pending.Args,args))pending.Sent=0;
                else LastMessage="Дождитесь ответа на предыдущее действие. При потере связи его можно повторить.";
                return;
            }
            if(operation==Guid.Empty){LastMessage="Не удалось подготовить действие. Откройте окно заново.";return;}
            if(action=="service-quote")ClearServiceQuote();
            pending=Make(action,args,operation??Guid.NewGuid(),false);LastMessage="Отправляем действие…";
        }
        Pending Make(string action,JObject args,Guid operation,bool warning)
        {
            var copy=(JObject)args.DeepClone();return new Pending{Operation=operation,Action=action,Args=copy,Warning=warning,Wire=new JObject{["server"]=serverId,["operation"]=operation.ToString("D"),["action"]=action,["args"]=copy}.ToString(Formatting.None)};
        }
        bool Send(Pending request)
        {
            if(network==null||!network.IsConnectedClient||network.CustomMessagingManager==null){LastMessage="Связь с миром отсутствует. Действие ждёт восстановления соединения.";return false;}
            try
            {
                int size=Encoding.UTF8.GetByteCount(request.Wire)*2+32;if(size>24000){LastMessage="Слишком большой запрос. Сократите текст формы.";return false;}
                using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(request.Wire);network.CustomMessagingManager.SendNamedMessage("s3-command",NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}
                request.Sent=Time.unscaledTime;nextSend=Time.unscaledTime+.25f;return true;
            }
            catch(Exception){LastMessage="Не удалось передать действие. Повтор сохранит ту же операцию.";nextSend=Time.unscaledTime+1;return false;}
        }
        public void Receive(string json)
        {
            if(string.IsNullOrEmpty(json)||json.Length>256000)return;
            try
            {
                var incoming=JObject.Parse(json);if(S(incoming,"server")!=serverId)return;
                ObserveS3PrivateOwner();
                if(S(incoming,"type")=="population-command")
                {
                    var own=Game?.LocalPlayer;
                    if(own==null||!own.IsOwner||!own.IsSpawned||own.PopulationOwner.Value.Admission.ToString()!=Game.S3ClientAdmissionScope
                        ||S(incoming,"admission")!=Game.S3ClientAdmissionScope||S(incoming,"body")!=own.PopulationOwner.Value.Body.ToString()
                        ||(ulong?)incoming["avatar"]!=own.NetworkObjectId)return;
                }
                // Unsolicited delivery не завершает чужой pending и не меняет mandatory warnings.
                if(S(incoming,"type")=="documents-offer"){ReceiveS3OwnDocuments(incoming);return;}
                if(S(incoming,"type")=="navigation-update"){ReceiveS3Navigation(incoming);return;}
                if(S(incoming,"type")=="zone-state"){if(privateOwner!=null&&S(incoming,"clientContext")==clientProjectionContext)ResponseReceived?.Invoke((JObject)incoming.DeepClone());return;}
                ReceiveS3OwnerProfile(incoming);
                FilterS3Navigation(incoming);
                Guid.TryParse(S(incoming,"operation"),out var op);Pending completed=null;
                if(pending!=null&&pending.Operation==op&&V(view,"worldOperator") is JObject&&
                    (pending.Action=="admin-world-content-adopt"||pending.Action=="admin-change"||pending.Action=="admin-world-profile"||pending.Action=="admin-zone"||pending.Action=="admin-climate"||pending.Action=="admin-zone-calendar"))
                {
                    var terminal=V(incoming,"worldEdit");string outcome=S(terminal,"outcome");
                    if(S(terminal,"operation")!=pending.Operation.ToString("D")||S(terminal,"action")!=pending.Action||outcome!="Accepted"&&outcome!="Rejected")
                    {LastMessage=S(incoming,"error").Length>0?HumanError(S(incoming,"error")):"Исход изменения ещё не подтверждён. Повтор сохраняет ту же операцию.";pending.Sent=Time.unscaledTime;return;}
                }
                if(pending!=null&&pending.Operation==op){completed=pending;pending=null;}
                if(deliveries.TryGetValue(op,out var delivered)){completed=delivered;deliveries.Remove(op);}
                foreach(var property in incoming.Properties())if(property.Name!="operation"&&property.Name!="message"&&property.Name!="error"&&property.Name!="detail")view[property.Name]=property.Value.DeepClone();
                if(V(incoming,"warnings") is JArray)
                {
                    var keys=new HashSet<string>(Rows("warnings").Select(WarningKey),StringComparer.Ordinal);paintedWarnings.RemoveWhere(key=>!keys.Contains(key));
                    foreach(var stale in deliveries.Where(pair=>!keys.Contains(WarningKey(pair.Value.Args))).Select(pair=>pair.Key).ToList())deliveries.Remove(stale);
                }
                if(Game!=null&&(V(incoming,"rooms") is JArray||V(incoming,"roomEquipment") is JArray))
                {
                    var presentation=Game.GetComponent<S3WorldPresentation>()??Game.gameObject.AddComponent<S3WorldPresentation>();
                    if(V(incoming,"rooms") is JArray rooms)presentation.ApplyRooms(rooms.ToObject<S3StorageBunker[]>());
                    if(V(incoming,"roomEquipment") is JArray equipment)presentation.ApplyEquipment(equipment.ToObject<S3StorageEquipment[]>());
                }
                if(V(incoming,"self") is JObject)loaded=true;
                if((I(V(view,"settings"),"rights")&16)==0)anonymousAuthor=null;
                string error=S(incoming,"error");if(error.Length>0){ClearServiceQuote();ClearDataEditConfirmation();LastMessage=HumanError(error);if(completed!=null&&(completed.Action=="bank-transfer"||completed.Action=="shop-buy"||completed.Action=="shop-sell")){transferQuote=null;tradeQuote=null;}}
                else
                {
                    string message=S(incoming,"message");if(message.Length>0)LastMessage=B(V(V(incoming,"detail"),"documents"),"receivedByClient")?"Документы переданы":HumanError(message);
                    var detail=V(incoming,"detail") as JObject;
                    if(completed?.Action=="admin-reveal")anonymousAuthor=detail?["anonymous_author"] as JObject;
                    if(completed?.Action=="admin-nlr-view"||completed?.Action=="admin-nlr-correct")nlrRestrictionPage=detail?["nlrRestriction"] as JObject;
                    if((I(V(view,"settings"),"rights")&1)==0)nlrRestrictionPage=null;
                    if(completed?.Action=="admin-corpse-scope-view")corpseScopePage=detail?["corpseScope"] as JObject;
                    if(completed?.Action=="admin-corpse-scope-resolve"){corpseScopePage=null;unresolvedCorpse="";}
                    if((I(V(view,"settings"),"rights")&4)==0){corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";}
                    if(completed?.Action=="service-quote")ReceiveServiceQuote(detail?["service"] as JObject);
                    else if(completed!=null&&IsPaidService(completed.Action,completed.Args))ClearServiceQuote();
                    if(completed?.Action=="admin-catalog"||completed?.Action=="admin-quest")ClearDataEditConfirmation();
                    if(completed?.Action=="bank-quote")transferQuote=(V(detail,"transfer") as JObject)?.DeepClone() as JObject;
                    if(completed?.Action=="shop-quote"||completed?.Action=="shop-sale-quote")
                    {
                        tradeQuote=(V(detail,"trade") as JObject)?.DeepClone() as JObject;tradeAction=completed.Action=="shop-quote"?"shop-buy":"shop-sell";
                        quoteTrader=S(completed.Args,"trader");quoteCatalog=S(completed.Args,"catalog");quoteItem=S(completed.Args,"item");quoteQuantity=I(completed.Args,"quantity",1);
                    }
                    if(completed?.Action=="bank-transfer")transferQuote=null;
                    if(completed?.Action=="shop-buy"||completed?.Action=="shop-sell")tradeQuote=null;
                    if(completed?.Action=="society"&&S(completed.Args,"command")=="DefineRank")
                    {if(S(completed.Args,"rank").Length==0)rankId=completed.Operation.ToString("D");creatingRank=false;}
                }
                nextView=Time.unscaledTime+5;
                ResponseReceived?.Invoke((JObject)incoming.DeepClone());
            }
            catch(Exception){ClearServiceQuote();ClearDataEditConfirmation();LastMessage="Ответ мира не удалось обработать. Обновите сведения и проверьте состояние действия.";}
        }
        void ClearS3GroupNavigation()
        {
            view["group"]=JValue.CreateNull();var map=view["map"] as JObject??new JObject();
            bool groupDestination=Rows(map,"groupMarks").Any(mark=>S(mark,"id")==destinationId);
            map["members"]=new JArray();map["groupMarks"]=new JArray();view["map"]=map;
            if(checks.TryGetValue("note-group",out bool groupNote)&&groupNote)
                foreach(var key in new[]{"note-id","note-text","note-x","note-z"})inputs.Remove(key);
            groupId=rankId="";if(groupDestination)destinationId="";checks["note-group"]=false;
        }
        void ClearS3PrivateViews()
        {
            ownerProfile=null;ownerProfileScope="";corpseScopePage=null;nlrRestrictionPage=null;unresolvedCorpse=resolvedCorpseRoom="";
            receivedDocuments.Clear();receivedDocumentTokens.Clear();documentsRecipient=destinationId="";
            view["nearbyDocuments"]=new JArray();view["map"]=new JObject();view.Remove("navigation");
            ownerMapUnix=0;ownerMapSample=Time.unscaledTime;
            foreach(var key in new[]{"note-id","note-text","note-x","note-z"})inputs.Remove(key);
            clientProjectionContext=Guid.NewGuid().ToString("N");navigationScope="";navigationEpoch=0;ClearS3GroupNavigation();
        }
        void ObserveS3PrivateOwner()
        {
            var owner=network!=null&&network.IsConnectedClient?Game?.LocalPlayer:null;
            string publicId=owner?.PublicId.Value.ToString()??"";
            if(ReferenceEquals(owner,privateOwner)&&publicId==privateOwnerPublicId)return;
            privateOwner=owner;privateOwnerPublicId=publicId;ClearS3PrivateViews();
        }
        public string OwnerProfileScope(S1Player owner)
        {
            ObserveS3PrivateOwner();
            if(owner==null||!ReferenceEquals(owner,privateOwner)||!owner.IsOwner||!owner.IsSpawned||privateOwnerPublicId.Length==0||
                network==null||!network.IsConnectedClient||string.IsNullOrEmpty(serverId))return "";
            return serverId+":"+clientProjectionContext+":"+privateOwnerPublicId;
        }
        public JObject ReadOwnerProfile(S1Player owner,string expectedScope)
        {
            string current=OwnerProfileScope(owner);
            return current.Length>0&&current==expectedScope&&ownerProfileScope==current&&ownerProfile!=null?(JObject)ownerProfile.DeepClone():null;
        }
        void ReceiveS3OwnerProfile(JObject incoming)
        {
            var self=incoming["self"] as JObject;var profile=self?["profile"] as JObject;
            // Приватный снимок хранится отдельно: stale self не попадёт с biography в общий view.
            self?.Remove("profile");
            string scope=OwnerProfileScope(privateOwner);
            if(scope.Length==0||S(incoming,"server")!=serverId||S(self,"publicId")!=privateOwnerPublicId||
                profile==null||profile.Count!=6||profile["clientContext"]?.Type!=JTokenType.String||S(profile,"clientContext")!=clientProjectionContext||
                profile["callsign"]?.Type!=JTokenType.String||profile["biography"]?.Type!=JTokenType.String||
                profile["appearance"]?.Type!=JTokenType.Integer||profile["skin"]?.Type!=JTokenType.Integer||profile["hair"]?.Type!=JTokenType.Integer)return;
            string callsign=S(profile,"callsign"),biography=S(profile,"biography");
            if(callsign.Length<3||callsign.Length>24||biography.Length>256||
                (callsign+biography).Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format)||
                N(profile,"appearance",-1)<0||N(profile,"appearance",-1)>7||N(profile,"skin",-1)<0||N(profile,"skin",-1)>7||
                N(profile,"hair",-1)<0||N(profile,"hair",-1)>15)return;
            ownerProfile=(JObject)profile.DeepClone();ownerProfileScope=scope;
        }
        bool FilterS3Navigation(JObject incoming)
        {
            if(incoming["map"]==null&&incoming["group"]==null)return false;
            var context=incoming["navigation"] as JObject;string scope=S(context,"scope");long epoch=N(context,"epoch");
            bool accepted=privateOwnerPublicId.Length>0&&S(context,"owner")==privateOwnerPublicId&&S(context,"clientContext")==clientProjectionContext&&
                Guid.TryParseExact(scope,"N",out var parsed)&&parsed!=Guid.Empty&&epoch>0&&
                (navigationScope.Length==0||scope==navigationScope)&&epoch>=navigationEpoch;
            if(!accepted){incoming.Remove("map");incoming.Remove("group");incoming.Remove("navigation");return false;}
            if(epoch>navigationEpoch){ClearS3GroupNavigation();navigationScope=scope;navigationEpoch=epoch;}
            return true;
        }
        void ReceiveS3Navigation(JObject incoming)
        {
            if(!FilterS3Navigation(incoming))return;
            foreach(var key in new[]{"map","group","navigation"})if(incoming[key]!=null)view[key]=incoming[key].DeepClone();
            ResponseReceived?.Invoke((JObject)incoming.DeepClone());
        }
        void ReceiveS3OwnDocuments(JObject incoming)
        {
            if(privateOwnerPublicId.Length==0||S(incoming,"recipient")!=privateOwnerPublicId||S(incoming,"clientContext")!=clientProjectionContext||
                !Guid.TryParseExact(S(incoming,"operation"),"D",out var operation)||operation==Guid.Empty||
                !Guid.TryParseExact(S(incoming,"delivery"),"N",out var token)||token==Guid.Empty)return;
            var document=incoming["document"] as JObject;
            if(document==null||document.Count!=3||document.Properties().Any(p=>p.Value.Type!=JTokenType.String||
                p.Name!="publicId"&&p.Name!="callsign"&&p.Name!="biography"))return;
            string publicId=S(document,"publicId"),callsign=S(document,"callsign"),biography=S(document,"biography");
            if(publicId.Length==0||publicId.Length>96||callsign.Length==0||callsign.Length>48||biography.Length>256||
                (publicId+callsign+biography).Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format))return;
            string delivery=token.ToString("N");
            if(!receivedDocumentTokens.Contains(delivery))
            {
                receivedDocuments.FirstOrDefault(row=>S(row,"publicId")==publicId)?.Remove();
                if(receivedDocuments.Count==8)receivedDocuments.RemoveAt(0);
                receivedDocuments.Add(document.DeepClone());receivedDocumentTokens.Enqueue(delivery);
                while(receivedDocumentTokens.Count>32)receivedDocumentTokens.Dequeue();
            }
            // Отдельный transport ACK не участвует в очереди gameplay/warning операций.
            if(network==null||!network.IsConnectedClient||network.CustomMessagingManager==null)return;
            string wire=new JObject{["server"]=serverId,["operation"]=operation.ToString("D"),["delivery"]=delivery}.ToString(Formatting.None);
            int size=Encoding.UTF8.GetByteCount(wire)*2+32;if(size>2048)return;
            try{using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(wire);network.CustomMessagingManager.SendNamedMessage("s3-documents-ack",NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}}
            catch(Exception){ } // Повтор owner intent доставит ту же карточку/token и повторит ACK.
        }
        void DrawS3OwnDocuments()
        {
            GUILayout.Label("Показать свои документы",heading);
            GUILayout.Label("Выберите живого адресата рядом. Ему передаются только ваши публичный ID, позывной и заполненная вами биография.",body);
            var recipient=Choose(Rows("nearbyDocuments"),ref documentsRecipient,r=>S(r,"callsign")+" · "+S(r,"publicId"),"documents-target","publicId");
            if(recipient==null)GUILayout.Label("Рядом нет доступных адресатов. Подойдите ближе и обновите сведения.",small);
            if(Button("documents-show","Показать свои документы",recipient!=null))Request("show-documents",new JObject{["recipient"]=documentsRecipient});
            if(receivedDocuments.Count==0)return;
            GUILayout.Label("Полученные документы",heading);
            foreach(var document in receivedDocuments)
            {
                GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label(S(document,"callsign")+" · "+S(document,"publicId"),body);
                GUILayout.Label(S(document,"biography").Length==0?"Биография не заполнена":S(document,"biography"),body);GUILayout.EndVertical();
            }
        }
        void Update()
        {
            if(Game!=null&&Game.IsDedicated)return;
            ObserveS3PrivateOwner();
#if !UNITY_SERVER
            if(BlocksControl)Game?.LocalPlayer?.Avatar?.SetPresentationBlocked(true);
#endif
            foreach(var warning in Rows("warnings"))
            {
                string key=WarningKey(warning);if(!paintedWarnings.Contains(key)||deliveries.Values.Any(p=>WarningKey(p.Args)==key))continue;
                var args=new JObject{["lot"]=S(warning,"lot"),["kind"]=V(warning,"kind")?.DeepClone(),["token"]=S(warning,"token")};
                var delivery=Make("warning-delivered",args,Guid.NewGuid(),true);deliveries[delivery.Operation]=delivery;
            }
            if(Time.unscaledTime<nextSend)return;
            var warningPending=deliveries.Values.FirstOrDefault(p=>p.Sent==0||Time.unscaledTime-p.Sent>5);
            if(warningPending!=null){Send(warningPending);return;}
            if(pending!=null){if(pending.Sent==0||Time.unscaledTime-pending.Sent>5)Send(pending);return;}
            if(network!=null&&network.IsConnectedClient&&Time.unscaledTime>=nextView)Request("view",new JObject());
        }

        public void Draw()
        {
            Styles();
            var self=V(view,"self");GUILayout.Label("ХОЗЯЙСТВО МИРА",heading);
            GUILayout.Label((S(self,"callsign").Length>0?S(self,"callsign")+" · ":"")+Money(Game?.LocalPlayer!=null?Game.LocalPlayer.Money.Value:N(self,"money"))+" · удержано на аукционе "+Money(N(self,"reserved"))+" · уровень "+I(self,"level",1),body);
            GUILayout.BeginHorizontal();GUILayout.Label(LastMessage,body);if(Button("refresh","Обновить",loaded))Request("view",new JObject());if(pending!=null&&Button("retry","Повторить ожидание"))pending.Sent=0;GUILayout.EndHorizontal();
            if(serviceQuote!=null)
            {
                bool previous=GUI.enabled;GUI.enabled=previous&&!BlocksControl&&pending==null;
                DrawServiceConfirmation();GUI.enabled=previous;return;
            }
            if(dataEditConfirmation!=null)
            {
                bool previous=GUI.enabled;GUI.enabled=previous&&!BlocksControl&&pending==null;
                DrawDataEditConfirmation();GUI.enabled=previous;return;
            }
            int next=S2HudNavigation.SelectionGrid(tab,Tabs,4,"s3tabs");if(next!=tab){tab=next;GUI.FocusControl(null);}
            if(!loaded){GUILayout.Label("Сведения появятся после соединения с игровым миром.",body);return;}
            bool enabled=GUI.enabled;GUI.enabled=enabled&&!BlocksControl&&pending==null;
            switch(tab){case 0:Bank();break;case 1:Shop();break;case 2:Auction();break;case 3:Quests();break;case 4:Society();break;case 5:Storage();break;case 6:Map();break;case 7:Administration();break;}
            GUI.enabled=enabled;
        }
        static bool IsPaidService(string action,JObject args)=>action=="auction-list"||action=="spawn-purchase"||action=="storage"&&PaidStorageCommands.Contains(S(args,"command"))||action=="society"&&S(args,"command")=="Create";
        void ClearServiceQuote(){serviceQuote=null;serviceConfirmationOperation=Guid.Empty;focusServiceConfirmation=false;}
        void ReceiveServiceQuote(JObject offered)
        {
            ClearServiceQuote();
            if(offered==null||!(offered["Args"] is JObject args)||!(offered["Action"]?.Type==JTokenType.String)||!IsPaidService((string)offered["Action"],args)||string.IsNullOrWhiteSpace((string)offered["Token"])||!(offered["Terms"] is JArray terms)||terms.Any(term=>term.Type!=JTokenType.String)||offered["Personal"]?.Type!=JTokenType.Integer||offered["Treasury"]?.Type!=JTokenType.Integer||offered["Total"]?.Type!=JTokenType.Integer)
            {LastMessage="Мир не передал полное предложение услуги. Запросите стоимость ещё раз.";return;}
            long personal=(long)offered["Personal"],treasury=(long)offered["Treasury"],total=(long)offered["Total"];
            if(personal<0||treasury<0||total<0||checked(personal+treasury)!=total||string.IsNullOrWhiteSpace((string)offered["Title"]))
            {LastMessage="Не удалось проверить сумму предложения. Запросите стоимость ещё раз.";return;}
            serviceQuote=(JObject)offered.DeepClone();serviceConfirmationOperation=Guid.NewGuid();focusServiceConfirmation=true;
        }
        void DrawServiceConfirmation()
        {
            if(focusServiceConfirmation){GUI.FocusControl(null);focusServiceConfirmation=false;}
            GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label("Подтверждение услуги",heading);GUILayout.Label((string)serviceQuote["Title"],heading);
            foreach(var term in (JArray)serviceQuote["Terms"])GUILayout.Label("• "+(string)term,body);
            GUILayout.Space(8);GUILayout.Label("Из личных средств: "+Money((long)serviceQuote["Personal"]),body);GUILayout.Label("Из казны группы: "+Money((long)serviceQuote["Treasury"]),body);GUILayout.Label("Полная стоимость: "+Money((long)serviceQuote["Total"]),heading);
            GUILayout.Label((bool?)serviceQuote["UsesTreasury"]==true?"Для оплаты используется казна группы. Нужны право на оплату услуг и достаточные средства.":"Оплата из личных средств. Убедитесь, что хватает денег и вам доступна эта услуга.",body);
            GUILayout.BeginHorizontal();
            if(Button("service-confirm","Подтвердить услугу и оплату"))
            {
                var args=(JObject)serviceQuote["Args"].DeepClone();args["token"]=(string)serviceQuote["Token"];Request((string)serviceQuote["Action"],args,serviceConfirmationOperation);
            }
            if(Button("service-cancel","Отмена")){ClearServiceQuote();LastMessage="Предложение закрыто. Услуга не выполнена.";GUI.FocusControl(null);}
            GUILayout.EndHorizontal();GUILayout.EndVertical();
        }
        void Bank()
        {
            Title("Электронные деньги");GUILayout.Label("Получатель получает всю указанную сумму. Комиссию отправитель платит сверх неё; перевод доступен и офлайн-получателю этого мира.",body);
            long pendingCredit=N(view["self"],"pendingAuctionCredit");
            if(pendingCredit>0){GUILayout.Label("Ожидающее начисление аукциона: "+Money(pendingCredit)+". Освободите место в кошельке и получите остаток.",body);if(Button("auction-money","Получить ожидающее начисление"))Request("auction-money",new JObject());}
            string recipient=Field("bank-recipient","Публичный ID получателя","",64),amount=Field("bank-amount","Сумма, ₽","100",12);
            if(Button("bank-quote","Рассчитать перевод")&&Positive(amount,out var value))Request("bank-quote",new JObject{["recipient"]=recipient.Trim(),["amount"]=value});
            if(transferQuote!=null)
            {
                GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label("Проверьте получателя и сумму",heading);
                GUILayout.Label(S(transferQuote,"RecipientCallsign")+" · "+S(transferQuote,"RecipientPublicId"),body);
                GUILayout.Label("Получит "+Money(N(transferQuote,"Amount"))+" · комиссия "+Money(N(transferQuote,"Fee"))+" · спишется "+Money(N(transferQuote,"Total")),body);
                bool matches=recipient.Trim()==S(transferQuote,"RecipientPublicId")&&int.TryParse(amount,out var typed)&&typed==N(transferQuote,"Amount");
                if(!matches)GUILayout.Label("Поля изменены. Рассчитайте новую котировку перевода.",body);
                if(Button("bank-confirm","Подтверждаю перевод",matches))Request("bank-transfer",new JObject{["recipient"]=S(transferQuote,"RecipientPublicId"),["amount"]=N(transferQuote,"Amount"),["token"]=S(transferQuote,"Token")});GUILayout.EndVertical();
            }
            Title("Контакты и согласие");GUILayout.Label("Контакт появляется у обоих после согласия получателя.",body);
            DrawS3OwnDocuments();
            foreach(var contact in Rows("contacts"))
            {
                GUILayout.BeginHorizontal();GUILayout.Label(S(contact,"callsign")+" · "+S(contact,"publicId"),body);
                if(Button("contact-pay:"+S(contact,"publicId"),"Перевести")){inputs["bank-recipient"]=S(contact,"publicId");transferQuote=null;}
                if(Button("contact-remove:"+S(contact,"publicId"),"Удалить"))Social("RemoveContact",new JObject{["recipient"]=S(contact,"publicId")});GUILayout.EndHorizontal();
            }
            string contactId=Field("contact-id","Публичный ID для знакомства","",64);
            if(Button("contact-request","Предложить добавить в контакты"))Social("RequestContact",new JObject{["recipient"]=contactId.Trim()});
            foreach(var request in Rows("contactRequests")){GUILayout.BeginHorizontal();GUILayout.Label("Предложение: "+S(request,"callsign")+" · "+S(request,"publicId"),body);if(Button("contact-accept:"+S(request,"publicId"),"Принять"))Social("AcceptContact",new JObject{["recipient"]=S(request,"publicId")});GUILayout.EndHorizontal();}
        }
        void Shop()
        {
            Title("Торговец");var trader=Choose(Rows("traders"),ref traderId,t=>S(t,"name")+(B(t,"near")?" · рядом":" · подойдите к торговцу"),"trader");
            if(trader==null){GUILayout.Label("Торговцев пока нет в полученных сведениях.",body);return;}
            GUILayout.Label("Запасы ограничены. Итоговая цена и состав покупки уточняются при подтверждении. Непринятые части сборки остаются у вас.",body);
            string quantity=Field("shop-count","Количество для покупки","1",5);
            foreach(var row in Rows(trader,"rows"))
            {
                string id=S(row,"id");GUILayout.BeginHorizontal();GUILayout.Label(ItemName(S(row,"name"))+" · запас "+I(row,"stock")+(B(row,"sell")?" · есть в продаже":" · не продаётся")+(B(row,"buy")?" · принимается к выкупу":" · выкуп закрыт"),body);
                if(Button("shop-row:"+id,"Рассчитать покупку…",B(trader,"near")&&B(row,"sell"))&&Positive(quantity,out var count)){catalogId=id;Request("shop-quote",new JObject{["trader"]=traderId,["catalog"]=id,["quantity"]=count});}GUILayout.EndHorizontal();
            }
            if(Fold("shop-sale","Продать вещь или полную сборку",true))
            {
                Inventory(ref saleItem,"sale");if(Button("shop-sale-quote","Показать продаваемые и возвращаемые части",B(trader,"near")&&saleItem.Length>0))Request("shop-sale-quote",new JObject{["trader"]=traderId,["item"]=saleItem});
            }
            if(tradeQuote!=null)
            {
                GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label(tradeAction=="shop-buy"?"Подтверждение покупки":"Подтверждение продажи",heading);
                foreach(var line in Rows(tradeQuote,"Lines"))GUILayout.Label((B(line,"Sold")?"Принято: ":"Возвращается: ")+ItemName(S(line,"CatalogId"))+" ×"+I(line,"Quantity")+" · "+Money(N(line,"Total"))+(S(line,"Reason").Length>0?" · "+S(line,"Reason"):""),body);
                GUILayout.Label("Итого "+Money(N(tradeQuote,"Total"))+(B(tradeQuote,"UsesTreasury")?" · вся покупка из казны группы":" · личные средства"),heading);
                if(quoteTrader!=traderId)GUILayout.Label("Котировка другого торговца. Выберите его либо получите новую котировку.",body);
                if(Button("shop-confirm",tradeAction=="shop-buy"?"Подтверждаю состав и оплату":"Подтверждаю продажу и возврат частей",quoteTrader==traderId))Request(tradeAction,new JObject{["trader"]=quoteTrader,["catalog"]=quoteCatalog,["item"]=quoteItem,["quantity"]=quoteQuantity,["token"]=S(tradeQuote,"Token")});
                if(Button("shop-dismiss","Закрыть котировку"))tradeQuote=null;GUILayout.EndVertical();
            }
        }
        void Auction()
        {
            Title("Аукцион мира");GUILayout.Label("Плата за выставление списывается сразу. Все ставки удерживаются до завершения. Проданный предмет нужно забрать у аукциониста в срок; вес срок не продлевает.",body);
            var lots=Rows("lots").Where(l=>I(l,"status")<2).ToList();var lot=Choose(lots,ref lotId,l=>S(l,"title")+" · "+AuctionState(l)+" · "+Money(Math.Max(N(l,"bid"),N(l,"initial"))),"lot");
            if(lot!=null)
            {
                GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label(S(lot,"title")+" · продавец "+Visible(S(lot,"seller")),heading);GUILayout.Label("Начальная "+Money(N(lot,"initial"))+" · ставка "+Money(N(lot,"bid"))+" · выкуп "+(N(lot,"buyout")>0?Money(N(lot,"buyout")):"не предусмотрен")+" · до "+Date(N(lot,"end")),body);
                if(I(lot,"status")==0)
                {
                    if(!B(lot,"own")){string bid=Field("auction-bid","Ваша ставка, ₽",Math.Max(1,N(lot,"bid")+1).ToString(CultureInfo.InvariantCulture),12);GUILayout.BeginHorizontal();if(Button("auction-bid","Сделать ставку",I(lot,"kind")==1)&&Positive(bid,out var value))LotCommand("auction-bid",lot,new JObject{["amount"]=value});if(Button("auction-buy","Купить сразу",I(lot,"kind")==0||N(lot,"buyout")>0))LotCommand("auction-buy",lot);GUILayout.EndHorizontal();}
                    else if(Button("auction-cancel","Отменить лот, вернуть вещь и плату",N(lot,"bid")==0))LotCommand("auction-cancel",lot);
                }
                else if(B(lot,"recipient")&&Button("auction-collect","Забрать предмет в инвентарь"))LotCommand("auction-collect",lot);
                GUILayout.EndVertical();
            }
            if(Fold("auction-list","Выставить новую вещь",true))
            {
                Inventory(ref auctionItem,"auction");auctionMode=S2HudNavigation.SelectionGrid(auctionMode,new[]{"Фиксированная цена","Торги со ставками"},2,"auction-kind");
                string initial=Field("auction-initial",auctionMode==0?"Цена, ₽":"Начальная цена, ₽","100",12),buyout=auctionMode==1?Field("auction-buyout","Мгновенный выкуп, ₽ · 0 без выкупа","0",12):initial;
                auctionDuration=S2HudNavigation.SelectionGrid(auctionDuration,new[]{"24 часа","48 часов","72 часа"},3,"auction-duration");
                GUILayout.Label("Перед передачей вещи вы увидите точную плату и условия продажи.",body);bool confirmed=true;
                if(Button("auction-list","Рассчитать плату за выставление",confirmed&&auctionItem.Length>0)&&Positive(initial,out var price)&&Nonnegative(buyout,out var instant))Request("auction-list",new JObject{["item"]=auctionItem,["kind"]=auctionMode,["initial"]=price,["buyout"]=instant,["duration"]=new[]{86400,172800,259200}[auctionDuration]});
            }
        }
        void LotCommand(string action,JToken lot,JObject args=null){args=args??new JObject();args["lot"]=S(lot,"id");args["version"]=N(lot,"version");Request(action,args);}
        void Quests()
        {
            Title("Дневник заданий");GUILayout.Label("Сдача предметов и получение наград происходят у соответствующего оператора. Невместившаяся предметная награда ждёт выдачи.",body);
            if(Fold("quest-offers","Доступные задания",true))foreach(var definition in Rows("questDefinitions"))
            {
                GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label(S(definition,"title")+(B(definition,"group")?" · для группы":" · личное"),heading);GUILayout.Label(S(definition,"description"),body);
                if(Button("quest-accept:"+S(definition,"id"),"Взять задание"))Request("quest-accept",new JObject{["quest"]=S(definition,"id"),["group"]=B(definition,"group")});GUILayout.EndVertical();
            }
            Title("Выполняемые задания");var run=Choose(Rows("runs"),ref runId,r=>S(r,"title")+" · "+QuestState(r),"run");
            if(run!=null)
            {
                Inventory(ref questItem,"quest");string quantity=Field("quest-count","Количество для сдачи","1",8);
                foreach(var objective in Rows(run,"objectives"))
                {
                    GUILayout.BeginHorizontal();GUILayout.Label(S(objective,"title")+" · "+N(objective,"count")+" / "+N(objective,"required"),body);
                    bool submission=Enum.TryParse(S(objective,"template"),out S1ItemTemplate requiredTemplate)&&Enum.IsDefined(typeof(S1ItemTemplate),requiredTemplate);
                    if(submission&&Button("quest-submit:"+S(objective,"id"),"Сдать выбранное",questItem.Length>0&&N(objective,"count")<N(objective,"required"))&&Positive(quantity,out var count))Request("quest-submit",new JObject{["run"]=runId,["objective"]=S(objective,"id"),["item"]=questItem,["quantity"]=count});GUILayout.EndHorizontal();
                }
                if(Button("quest-complete","Завершить выполненное задание"))Request("quest-complete",new JObject{["run"]=runId});
            }
            if(Fold("quest-rewards","Награды, ожидающие выдачи",true))
            {
                string quantity=Field("reward-count","Количество награды за один раз","1",8);
                foreach(var reward in Rows("rewards"))foreach(var item in Rows(reward,"items"))
                {
                    GUILayout.BeginHorizontal();GUILayout.Label(S(reward,"title")+" · "+ItemName(S(item,"name"))+" · осталось "+N(item,"remaining"),body);
                    if(Button("reward:"+S(reward,"id")+":"+S(item,"id"),"Получить",N(item,"remaining")>0)&&Positive(quantity,out var count))Request("quest-claim",new JObject{["reward"]=S(reward,"id"),["item"]=S(item,"id"),["quantity"]=count});GUILayout.EndHorizontal();
                }
            }
        }
        void Society()
        {
            var group=V(view,"group") as JObject;Title(group==null?"Объединения":"Моя группа · "+S(group,"name")+" ["+S(group,"tag")+"]");
            if(group!=null)
            {
                groupId=S(group,"id");GUILayout.Label("Казна "+Money(N(group,"treasury"))+" · оплата торговли из казны "+(B(group,"tradeFunding")?"разрешена":"выключена"),body);
                if(Fold("group-members","Участники и приглашения",true))
                {
                    foreach(var member in Rows(group,"members"))
                    {
                        GUILayout.BeginHorizontal();GUILayout.Label(S(member,"callsign")+" · "+RankName(group,S(member,"rank")),body);
                        if(Button("member-select:"+S(member,"publicId"),"Выбрать"))inputs["group-recipient"]=S(member,"publicId");GUILayout.EndHorizontal();
                    }
                    string recipient=Field("group-recipient","Публичный ID участника или кандидата","",64);
                    GUILayout.BeginHorizontal();if(Button("group-invite","Пригласить"))Social("Invite",new JObject{["recipient"]=recipient.Trim()});if(Button("group-kick","Исключить"))Social("Kick",new JObject{["recipient"]=recipient.Trim()});GUILayout.EndHorizontal();
                    foreach(var application in Rows(group,"applications")){GUILayout.BeginHorizontal();GUILayout.Label("Заявка: "+S(application,"callsign")+" · "+S(application,"publicId"),body);if(Button("approve:"+S(application,"publicId"),"Принять"))Social("ApproveApplication",new JObject{["recipient"]=S(application,"publicId")});if(Button("reject:"+S(application,"publicId"),"Отклонить"))Social("RejectApplication",new JObject{["recipient"]=S(application,"publicId")});GUILayout.EndHorizontal();}
                    foreach(var invitation in Rows(group,"invitations"))GUILayout.Label("Приглашение отправлено: "+S(invitation,"callsign"),small);
                    if(Fold("group-app-manual","Действия с заявкой по публичному ID")){GUILayout.BeginHorizontal();if(Button("group-approve-manual","Принять заявку выбранного"))Social("ApproveApplication",new JObject{["recipient"]=recipient.Trim()});if(Button("group-reject-manual","Отклонить заявку выбранного"))Social("RejectApplication",new JObject{["recipient"]=recipient.Trim()});GUILayout.EndHorizontal();}
                }
                if(Fold("group-finance","Казна и оплата торговли",true))
                {
                    string amount=Field("group-money","Сумма, ₽","100",12);GUILayout.BeginHorizontal();if(Button("group-deposit","Внести в казну")&&Positive(amount,out var deposit))Social("Deposit",new JObject{["amount"]=deposit});if(Button("group-withdraw","Снять из казны")&&Positive(amount,out var withdraw))Social("Withdraw",new JObject{["amount"]=withdraw});GUILayout.EndHorizontal();
                    GUILayout.Label("При нехватке личных денег разрешённая покупка оплачивается казной целиком. Разрешение снимать деньги на руки задаётся отдельно.",body);
                    if(Button("group-funding",B(group,"tradeFunding")?"Выключить оплату покупок из казны":"Разрешить оплату покупок из казны"))Social("SetTradeFunding",new JObject{["enabled"]=!B(group,"tradeFunding")});
                }
                if(Fold("group-ranks","Ранги и отдельные права"))
                {
                    string previous=rankId;var rank=Choose(Rows(group,"ranks"),ref rankId,r=>S(r,"name"),"rank");if(previous!=rankId&&rank!=null){creatingRank=false;inputs["rank-name"]=S(rank,"name");rankPermissions=I(rank,"permissions");}
                    if(Button("rank-new","Новый ранг")){creatingRank=true;inputs["rank-name"]="Новый ранг";rankPermissions=0;}
                    if(creatingRank&&rank!=null&&Button("rank-edit-existing","Редактировать выбранный существующий ранг")){creatingRank=false;inputs["rank-name"]=S(rank,"name");rankPermissions=I(rank,"permissions");}
                    string name=Field("rank-name","Название ранга","Участник",40);rankPermissions=Rights(rankPermissions,GroupBits,GroupRights,"group-right");
                    if(Button("rank-save",creatingRank?"Создать ранг с выбранными правами":"Сохранить ранг и выбранные права"))Social("DefineRank",new JObject{["rank"]=creatingRank?"":rankId,["name"]=name.Trim(),["permissions"]=rankPermissions});
                    string recipient=Field("rank-recipient","Кому назначить ранг · публичный ID",GetInput("group-recipient",""),64);
                    if(Button("rank-assign","Назначить выбранный ранг",rankId.Length>0&&!creatingRank))Social("AssignRank",new JObject{["rank"]=rankId,["recipient"]=recipient.Trim()});
                }
                if(Fold("group-manage","Название, набор и руководство"))
                {
                    string name=Field("group-name","Название",S(group,"name"),64),tag=Field("group-tag","Тег",S(group,"tag"),12);
                    if(Button("group-rename","Сохранить название и тег"))Social("Rename",new JObject{["name"]=name.Trim(),["tag"]=tag.Trim()});
                    recruitment=S2HudNavigation.SelectionGrid(recruitment,new[]{"По приглашениям","По заявкам","Открытый набор"},3,"recruitment");
                    if(Button("group-recruitment","Сохранить способ вступления"))Social("Recruitment",new JObject{["mode"]=new[]{"Invitation","Application","Open"}[recruitment]});
                    string successor=Field("group-successor","Публичный ID нового лидера","",64);
                    bool leadership=Check("group-leadership-confirm","Подтверждаю передачу руководства выбранному участнику");if(Button("group-leadership","Передать руководство",leadership))Social("TransferLeadership",new JObject{["successor"]=successor.Trim()});
                    bool leave=Check("group-leave-confirm","Подтверждаю выход из группы");if(Button("group-leave","Выйти из группы",leave))Social("Leave");
                    bool dissolve=Check("group-dissolve-confirm","Подтверждаю роспуск группы и расчёт по её правилам");if(Button("group-dissolve","Распустить группу",dissolve&&B(group,"leaderSelf")))Social("Dissolve");
                }
            }
            else groupId="";
            if(Fold("group-directory","Найти объединение / ответить на приглашение",group==null))foreach(var entry in Rows("groups"))
            {
                GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label(S(entry,"name")+" ["+S(entry,"tag")+"] · "+KindName(S(entry,"kind"))+" · "+RecruitmentName(S(entry,"recruitment")),body);
                GUILayout.BeginHorizontal();if(B(entry,"invited")&&Button("group-accept:"+S(entry,"id"),"Принять приглашение"))Social("AcceptInvitation",new JObject{["group"]=S(entry,"id")});
                if(Button("group-apply:"+S(entry,"id"),B(entry,"applied")?"Заявка отправлена":"Подать заявку",!B(entry,"applied")&&group==null))Social("ApplyToJoin",new JObject{["group"]=S(entry,"id")});
                if(Button("group-join:"+S(entry,"id"),"Вступить в открытый набор",group==null&&IsOpen(entry)))Social("JoinOpen",new JObject{["group"]=S(entry,"id")});GUILayout.EndHorizontal();GUILayout.EndVertical();
            }
            if(group==null&&Fold("group-create","Зарегистрировать своё объединение"))
            {
                groupKind=S2HudNavigation.SelectionGrid(groupKind,new[]{"Группировка","Отряд"},2,"group-kind");string name=Field("group-create-name","Название","",64),tag=Field("group-create-tag","Тег","",12);
                GUILayout.Label("Создание оформляется у регистратора. Доступ зависит от уровня, репутации и игрового опыта; потребуется игровая плата.",body);
                if(Button("group-create","Подать документы на создание"))Social("Create",new JObject{["kind"]=groupKind==0?"Faction":"Squad",["name"]=name.Trim(),["tag"]=tag.Trim()});
            }
        }
        void Social(string command,JObject args=null){args=args??new JObject();args["command"]=command;string currentGroup=S(V(view,"group"),"id");if(V(args,"group")==null&&currentGroup.Length>0)args["group"]=currentGroup;Request("society",args);}
        void Storage()
        {
            Title("Вещи, хранилища и комнаты");GUILayout.Label("Операции доступны у соответствующей точки или внутри своей комнаты. Вещи сохраняют состояние; перевес не выдаёт их на землю.",body);
            Choose(Rows("points"),ref pointId,p=>S(p,"name")+(B(p,"near")?" · рядом":""),"point");
            if(Fold("storage-items","Переложить имущество",true))
            {
                var container=Choose(Rows("containers"),ref containerId,c=>S(c,"title")+" · "+Weight(N(c,"weight"))+" / "+Weight(N(c,"capacity")),"container");Inventory(ref depositItem,"deposit");
                if(container!=null)
                {
                    string kind=S(container,"kind");string deposit=ContainerCommand(kind,true),withdraw=ContainerCommand(kind,false);
                    var args=StorageArgs();if(S(container,"equipment").Length>0)args["equipment"]=S(container,"equipment");if(S(container,"bunker").Length>0)args["bunker"]=S(container,"bunker");args["item"]=depositItem;
                    if(Button("storage-deposit","Убрать выбранную вещь целиком",depositItem.Length>0))Store(deposit,args);
                    var item=Choose(Rows(container,"items"),ref storedItem,i=>ItemName(S(i,"name"))+" ×"+I(i,"quantity"),"stored-item");
                    if(Button("storage-withdraw","Забрать выбранную вещь",item!=null)){args["item"]=storedItem;Store(withdraw,args);}
                }
                else GUILayout.Label("Хранилище появится после подхода к доступной точке. Личное хранение создаётся при первом внесении.",body);
                if(container==null&&Button("storage-personal-first","Внести выбранное в личное хранилище",depositItem.Length>0))Store("DepositPersonal",new JObject{["item"]=depositItem});
            }
            if(Fold("storage-room","Комнаты и содержание",true))
            {
                var bunker=Choose(Rows("bunkers"),ref bunkerId,b=>S(b,"title")+" · уровень "+I(b,"level",1)+(B(b,"inside")?" · вы внутри":"")+" · оплачено до "+Date(N(b,"paid")),"bunker");
                if(bunker!=null)
                {
                    GUILayout.Label("Задолженность "+Money(N(bunker,"debt"))+". Просрочка ограничивает услуги; личные вещи не стираются.",body);
                    GUILayout.BeginHorizontal();if(Button("room-enter","Войти",!B(bunker,"inside")))Store("EnterBunker");if(Button("room-exit","Выйти",B(bunker,"inside")))Store("ExitBunker");GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();if(Button("room-rent","Продлить содержание"))Store("RenewRent");if(Button("room-upgrade","Улучшить комнату"))Store("UpgradeBunker");GUILayout.EndHorizontal();
                }
                if(Check("room-buy-confirm","Подтверждаю покупку личной комнаты у оператора")&&Button("room-buy","Купить личную комнату"))Store("BuyPersonalBunker");
            }
            if(Fold("storage-equipment","Оснащение и шкафы"))
            {
                var equipment=Choose(Rows("equipment"),ref equipmentId,e=>S(e,"title")+(B(e,"permanent")?" · собственность":" · аренда до "+Date(N(e,"paid")))+(B(e,"usable")?"":" · недоступно"),"equipment");
                if(equipment!=null)
                {
                    if(S(equipment,"bunker").Length>0)bunkerId=S(equipment,"bunker");string slot=Field("equipment-slot","Место установки в комнате · с первого","1",3);
                    GUILayout.BeginHorizontal();if(Button("equipment-place","Установить",B(equipment,"owned"))&&Positive(slot,out var position))Store("PlaceEquipment",new JObject{["slot"]=position-1});if(Button("equipment-remove","Снять",B(equipment,"owned")))Store("RemoveEquipment");GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();if(Button("equipment-renew","Продлить аренду",!B(equipment,"permanent")&&B(equipment,"owned")))Store("RenewEquipment");if(Button("cupboard-expand","Расширить шкаф",B(equipment,"owned")&&S(equipment,"kind")=="Cupboard"))Store("ExpandCupboard");GUILayout.EndHorizontal();
                }
                int choice=GetChoice("equipment-choice",0);choice=S2HudNavigation.SelectionGrid(choice,EquipmentNames,3,"equipment-kind");inputs["equipment-choice"]=choice.ToString(CultureInfo.InvariantCulture);
                bool permanent=Check("equipment-permanent","Купить навсегда · выключено означает аренду");
                if(Button("equipment-buy","Приобрести выбранное оснащение"))Store("BuyEquipment",new JObject{["kind"]=EquipmentKinds[choice],["permanent"]=permanent});
            }
            if(Fold("storage-guide","Проводник"))
            {
                GUILayout.Label("Проводник проверит маршрут, состояние персонажа, боевой период, ограничения и вес перед списанием.",body);
                foreach(var route in Rows("guideRoutes"))if(Button("guide-route:"+S(route,"point")+":"+S(route,"id")+":"+S(route,"destination"),"К проводнику: "+S(route,"title")+" · "+Money(N(route,"price"))))
                    Store("Travel",new JObject{["point"]=S(route,"point"),["route"]=S(route,"id"),["destination"]=S(route,"destination")});
                if(Button("travel-backup","От заставы в запасной лагерь"))Store("Travel",new JObject{["point"]="guide-main",["route"]="camp-road",["destination"]="backup"});
                if(Button("travel-main","Из запасного лагеря на заставу"))Store("Travel",new JObject{["point"]="guide-backup",["route"]="road-camp",["destination"]="main"});
                if(Button("travel-from-room-main","Из комнаты на заставу"))Store("Travel",new JObject{["route"]="bunker-main",["destination"]="main"});
                if(Button("travel-from-room-backup","Из комнаты в запасной лагерь"))Store("Travel",new JObject{["route"]="bunker-backup",["destination"]="backup"});
            }
        }
        JObject StorageArgs()=>new JObject{["point"]=pointId,["bunker"]=bunkerId,["equipment"]=equipmentId};
        void Store(string command,JObject args=null){var merged=StorageArgs();if(args!=null)foreach(var property in args.Properties())merged[property.Name]=property.Value.DeepClone();merged["command"]=command;Request("storage",merged);}
        void Map()
        {
            Title("Карта и ориентирование");GUILayout.Label("Известные дороги и места, личные заметки и разрешённые групповые отметки. Опасности и противники автоматически не раскрываются.",body);
            miniMap=S2HudNavigation.Toggle(miniMap,"Показывать миникарту и азимут");
            Rect rect=GUILayoutUtility.GetRect(200,340,GUILayout.ExpandWidth(true));DrawMap(rect,false);
            var map=V(view,"map");long mapNow=OwnerMapNow();var death=V(map,"lastDeath");
            if(death is JObject)GUILayout.Label("† Последняя смерть · "+MapCoordinates(death)+" · граница "+F(death,"radius").ToString("0",CultureInfo.InvariantCulture)+" м · "+OwnerNlrStatus(death,mapNow),body);
            foreach(var zone in Rows(map,"nlrZones").Where(z=>N(z,"active")<=mapNow&&N(z,"expires")>mapNow))
                GUILayout.Label("NLR · "+MapCoordinates(zone)+" · граница "+F(zone,"radius").ToString("0",CultureInfo.InvariantCulture)+" м · осталось "+OwnerMapTime(N(zone,"expires")-mapNow),body);
            if(B(map,"lastDeathHasMore")||B(V(V(map,"pages"),"nlrZones"),"hasMore"))GUILayout.Label("Часть личных запретов не поместилась. Обновите карту.",body);
            foreach(var place in Rows(V(view,"map"),"places"))GUILayout.Label("• "+S(place,"name"),small);
            if(Fold("map-notes","Заметки и групповые метки",true))
            {
                foreach(var note in Rows(V(view,"map"),"notes"))NoteRow(note,false);
                foreach(var mark in Rows(V(view,"map"),"groupMarks"))NoteRow(mark,true);
                if(Button("note-new","Новая заметка")){inputs["note-id"]="";inputs["note-text"]="";checks["note-group"]=false;}
                bool shared=Check("note-group","Групповая метка · нужны соответствующие права");
                var bounds=MapBounds();
                string text=Field("note-text","Текст заметки","",160),x=Field("note-x","По горизонтали · "+bounds.x.ToString("G",CultureInfo.InvariantCulture)+"…"+bounds.y.ToString("G",CultureInfo.InvariantCulture),"0",16),z=Field("note-z","По вертикали · "+bounds.z.ToString("G",CultureInfo.InvariantCulture)+"…"+bounds.w.ToString("G",CultureInfo.InvariantCulture),"0",16);
                bool destination=Check("note-destination","Сохранить как цель компаса");
                GUILayout.BeginHorizontal();
                if(Button("note-position","Использовать моё место")&&Game?.LocalPlayer!=null){inputs["note-x"]=Game.LocalPlayer.transform.position.x.ToString("F1",CultureInfo.InvariantCulture);inputs["note-z"]=Game.LocalPlayer.transform.position.z.ToString("F1",CultureInfo.InvariantCulture);}
                if(Button("note-save","Сохранить заметку")&&Coordinate(x,bounds.x,bounds.y,out var px)&&Coordinate(z,bounds.z,bounds.w,out var pz))Social(shared?"SaveGroupMark":"SavePersonalNote",new JObject{["mark"]=GetInput("note-id",""),["text"]=text.Trim(),["x"]=px,["z"]=pz,["destination"]=destination});GUILayout.EndHorizontal();
            }
            if(Fold("map-members","Участники группы на карте"))foreach(var member in Rows(V(view,"map"),"members"))GUILayout.Label(S(member,"callsign")+" · "+DistanceTo(F(member,"x"),F(member,"z")),body);
        }
        void NoteRow(JToken note,bool group)
        {
            GUILayout.BeginHorizontal();GUILayout.Label((group?"Группа · ":"Личная · ")+S(note,"text")+" · "+DistanceTo(F(note,"x"),F(note,"z")),body);
            if(Button("note-compass:"+S(note,"id"),"На компас"))destinationId=S(note,"id");
            if(Button("note-edit:"+S(note,"id"),"Изменить")){inputs["note-id"]=S(note,"id");inputs["note-text"]=S(note,"text");inputs["note-x"]=F(note,"x").ToString("G",CultureInfo.InvariantCulture);inputs["note-z"]=F(note,"z").ToString("G",CultureInfo.InvariantCulture);checks["note-group"]=group;checks["note-destination"]=B(note,"destination");}
            if(Button("note-delete:"+S(note,"id"),"Удалить"))Social(group?"DeleteGroupMark":"DeletePersonalNote",new JObject{["mark"]=S(note,"id")});GUILayout.EndHorizontal();
        }
        void CorpseScopeAdministration(JToken settings,int rights)
        {
            if((rights&4)==0){corpseScopePage=null;return;}
            if(!Fold("admin-corpse-space","Исходное пространство старого тела"))return;
            GUILayout.Label("Подтверждайте только установленное исходное пространство смерти. Текущее место владельца и совпадение координат не доказывают его. Вещи и срок исчезновения сохраняются.",body);
            if(Button("corpse-scope-first","Загрузить первые страницы"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]="",["afterRooms"]=""});
            if(corpseScopePage==null)return;
            var corpse=Choose(Rows(corpseScopePage,"corpses"),ref unresolvedCorpse,c=>S(c,"id")+" · смерть "+Date(N(c,"death")),"corpse-scope-body");
            string nextBody=S(corpseScopePage,"nextCorpses");
            if(nextBody.Length>0&&Button("corpse-scope-next-bodies","Следующие тела"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]=nextBody,["afterRooms"]=S(corpseScopePage,"afterRooms")});
            if(!checks.ContainsKey("corpse-scope-surface"))checks["corpse-scope-surface"]=true;
            bool surface=Check("corpse-scope-surface","Исходное пространство — поверхность");
            JToken room=null;
            if(!surface){
                room=Choose(Rows(corpseScopePage,"rooms"),ref resolvedCorpseRoom,r=>S(r,"title")+(B(r,"closed")?" · закрыто":""),"corpse-scope-room");
                string nextRoom=S(corpseScopePage,"nextRooms");
                if(nextRoom.Length>0&&Button("corpse-scope-next-rooms","Следующие помещения"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]=S(corpseScopePage,"afterCorpses"),["afterRooms"]=nextRoom});
            }
            if(corpse==null){GUILayout.Label("На этой странице нет старых тел с неизвестным пространством.",body);return;}
            GUILayout.Label("Тело v"+N(corpse,"version")+" · XYZ "+S(corpse,"x")+", "+S(corpse,"y")+", "+S(corpse,"z")+" · исчезнет "+Date(N(corpse,"expires")),body);
            string reason=Field("corpse-scope-reason","Основание и источник подтверждения исходного пространства","",256);
            string destination=surface?"Surface":room==null?"":S(room,"id");
            bool current=N(settings,"revision")==N(corpseScopePage,"revision");
            if(!current)GUILayout.Label("Настройки мира изменились. Загрузите страницу заново перед подтверждением.",body);
            bool confirmed=Check("corpse-scope-confirm:"+S(corpse,"id")+":"+N(corpse,"version")+":"+destination+":"+N(settings,"revision"),"Подтверждаю установленное исходное пространство и запись основания в аудит");
            if(Button("corpse-scope-resolve","Подтвердить пространство тела",current&&confirmed&&destination.Length>0&&reason.Trim().Length>=3))
                Request("admin-corpse-scope-resolve",new JObject{["corpse"]=S(corpse,"id"),["version"]=N(corpse,"version"),["revision"]=N(settings,"revision"),["space"]=surface?"Surface":"Room",["room"]=surface?"":destination,["reason"]=reason.Trim()});
        }
        void NlrRestrictionAdministration(JToken settings,int rights)
        {
            if((rights&1)==0){nlrRestrictionPage=null;return;}
            if(!Fold("admin-nlr","Коррекция ограничения NLR"))return;
            string recipient=Field("admin-nlr-recipient","Публичный ID игрока","",64).Trim();
            if(Button("admin-nlr-view","Проверить ограничение NLR",recipient.Length>0))Request("admin-nlr-view",new JObject{["recipient"]=recipient});
            if(nlrRestrictionPage==null||!string.Equals(recipient,S(nlrRestrictionPage,"recipient"),StringComparison.OrdinalIgnoreCase))return;
            if(!B(nlrRestrictionPage,"active")){GUILayout.Label("Активного ограничения NLR нет.",body);return;}
            GUILayout.Label("Ограничение доступа к этому миру до "+Date(N(nlrRestrictionPage,"until"))+". После снятия действует обычный порядок возрождения.",body);
            string reason=Field("admin-nlr-reason","Основание коррекции","",256).Trim();
            bool current=N(settings,"revision")==N(nlrRestrictionPage,"revision");
            if(!current)GUILayout.Label("Настройки изменились. Проверьте ограничение заново.",body);
            bool confirm=Check("admin-nlr-confirm:"+recipient+":"+N(nlrRestrictionPage,"version")+":"+S(nlrRestrictionPage,"operation")+":"+N(settings,"revision"),"Подтверждаю снятие выбранного ограничения и запись основания в аудит");
            if(Button("admin-nlr-correct","Снять ограничение с аудитом",current&&confirm&&reason.Length>=3))Request("admin-nlr-correct",new JObject{["recipient"]=recipient,["version"]=N(nlrRestrictionPage,"version"),["banOperation"]=S(nlrRestrictionPage,"operation"),["revision"]=N(settings,"revision"),["reason"]=reason});
        }
        void Administration()
        {
            var settings=V(view,"settings");int rights=I(settings,"rights");Title("Управление игровым миром");GUILayout.Label("Изменения требуют локального права этого мира и основания. Сервер повторно проверяет права и версию настроек.",body);
            string previous=adminKey;var entry=Choose(Rows(settings,"entries"),ref adminKey,e=>S(e,"name")+" · "+S(e,"value")+" "+S(e,"unit"),"setting","key");
            if(entry!=null)
            {
                if(previous!=adminKey)inputs["admin-value"]=S(entry,"value");GUILayout.Label(S(entry,"name")+" · допустимо "+S(entry,"min")+"…"+S(entry,"max")+" "+S(entry,"unit")+
                    ((bool?)entry["integer"]==true?" · целое число":"")+" · исходное "+S(entry,"initial"),body);
                if(entry["initial"]!=null&&Button("admin-initial","Подставить исходное значение"))inputs["admin-value"]=S(entry,"initial");
                string value=Field("admin-value","Новое значение",S(entry,"value"),32),reason=Field("admin-reason","Основание изменения","",256);
                if(Button("admin-change","Применить изменение",rights!=0)&&DecimalValue(value,out var number))Request("admin-change",new JObject{["revision"]=N(settings,"revision"),["key"]=adminKey,["value"]=number,["reason"]=reason.Trim()});
            }
            if((rights&32)!=0&&Fold("admin-roles","Локальные права администратора"))
            {
                string recipient=Field("admin-role-recipient","Публичный ID игрока","",64),reason=Field("admin-role-reason","Основание выдачи или отзыва прав","",256);worldPermissions=Rights(worldPermissions,WorldBits,WorldRights,"world-right");
                if(Button("admin-role","Сохранить локальные права"))Request("admin-role",new JObject{["revision"]=N(settings,"revision"),["recipient"]=recipient.Trim(),["rights"]=worldPermissions,["reason"]=reason.Trim()});
            }
            if((rights&2)!=0&&Fold("admin-money","Коррекция игровых денег"))
            {
                string recipient=Field("admin-money-recipient","Публичный ID игрока","",64),balance=Field("admin-money-balance","Итоговый личный баланс, ₽","0",12),reason=Field("admin-money-reason","Основание коррекции","",256);
                bool confirmed=Check("admin-money-confirm","Подтверждаю установку указанного итогового баланса");
                if(Button("admin-money","Установить баланс",confirmed)&&Nonnegative(balance,out var value))Request("admin-money",new JObject{["revision"]=N(settings,"revision"),["recipient"]=recipient.Trim(),["balance"]=value,["reason"]=reason.Trim()});
            }
            if((rights&2)!=0&&Fold("admin-auction","Техническая отмена аукциона")){
                var lot=Choose(Rows("lots").Where(l=>I(l,"status")==0).ToList(),ref adminLotId,l=>S(l,"title")+" · "+Visible(S(l,"seller"))+" · "+Money(Math.Max(N(l,"bid"),N(l,"initial"))),"admin-auction-lot");
                if(lot!=null){
                    GUILayout.Label("Активный лот v"+N(lot,"version")+". Вещь вернётся продавцу, все удержания и плата за выставление будут возвращены. Операция запишется в аудит.",body);
                    string reason=Field("admin-auction-reason","Основание технической отмены","",256);
                    bool confirmed=Check("admin-auction-confirm:"+S(lot,"id")+":"+N(lot,"version")+":"+N(settings,"revision"),"Подтверждаю техническую отмену указанного лота");
                    if(Button("admin-auction-cancel","Отменить с возвратами и аудитом",confirmed))Request("auction-technical-cancel",new JObject{["lot"]=S(lot,"id"),["version"]=N(lot,"version"),["revision"]=N(settings,"revision"),["reason"]=reason.Trim()});
                }
            }
            NlrRestrictionAdministration(settings,rights);
            CorpseScopeAdministration(settings,rights);
            if((rights&16)==0)anonymousAuthor=null;
            else if(Fold("admin-reveal","Раскрытие анонимного автора")){
                string reference=Field("admin-reveal-reference","Номер анонимного сообщения","",32),reason=Field("admin-reveal-reason","Основание раскрытия","",256);
                bool confirmed=Check("admin-reveal-confirm","Подтверждаю раскрытие с записью основания в аудит");
                if(Button("admin-reveal","Раскрыть автора",confirmed))Request("admin-reveal",new JObject{["reference"]=reference.Trim(),["revision"]=N(settings,"revision"),["reason"]=reason.Trim()});
                if(anonymousAuthor!=null)GUILayout.Label("Автор: "+S(anonymousAuthor,"callsign")+" · "+S(anonymousAuthor,"public_id")+" · "+Date(N(anonymousAuthor,"at")),body);
            }
            WorldContentAdministration(settings,rights);
            WorldOperatorView(rights);
            DataEditorsView(rights);
            if(Fold("admin-audit","Журнал изменений",true))foreach(var item in Rows("audit").Reverse().Take(50))GUILayout.Label(Date(N(item,"unix"))+" · "+Visible(S(item,"actor"))+" · "+AuditAction(S(item,"action"))+" · "+Visible(S(item,"reason"))+" · "+AuditValue(S(item,"before"))+" → "+AuditValue(S(item,"after")),body);
            if(rights==0)GUILayout.Label("Для этого персонажа локальные административные действия недоступны.",body);
        }

        void WorldContentAdministration(JToken settings,int rights)
        {
            var content=V(view,"worldContent") as JObject;
            if((rights&12)!=12||content==null||content.Count==0||!Fold("admin-world-content","Службы и территории карты"))return;
            GUILayout.Label("Поселения: 3 · службы: "+I(content,"services")+" · территории: "+I(content,"territories")+". "+(B(content,"adopted")?"Текущий пакет уже применён.":"Новый пакет ожидает применения."),body);
            if(B(content,"adopted"))return;
            GUILayout.Label("Применение добавляет службы поселений и определения территорий. Существующие запасы, деньги и владельцы сохраняются.",small);
            string reason=Field("world-content-reason","Основание применения пакета","",256);
            long revision=N(settings,"revision");bool current=revision==N(content,"administration_revision")&&S(content,"manifest").Length==64;
            bool confirm=Check("world-content-confirm:"+S(content,"manifest")+":"+revision,"Подтверждаю применение пакета карты");
            if(Button("world-content-adopt","Применить службы и территории",current&&confirm&&reason.Trim().Length>=3))
                Request("admin-world-content-adopt",new JObject{["manifest"]=S(content,"manifest"),["revision"]=revision,["reason"]=reason.Trim()});
        }
        static string WorldEventText(string value)=>value=="Emission"?"Выброс":value=="PsiStorm"?"Пси-буря":value=="Reform"?"Переформирование":value;
        static string WorldWeatherText(string value)
        {switch(value){case "Clear":return "ясно";case "Cloudy":return "облачно";case "Rain":return "дождь";case "Fog":return "туман";case "Wind":return "ветер";case "Thunderstorm":return "гроза";case "Snow":return "снег";case "Frost":return "мороз";default:return value;}}
        void WorldOperatorView(int rights)
        {
            var world=V(view,"worldOperator") as JObject;if((rights&4)==0||world==null||world.Count==0)return;
            long revision=N(world,"revision");
            if(Fold("admin-world-operator","Зона, погода и календарь",true))
            {
                GUILayout.Label("Время суток: "+F(world,"hour").ToString("F2",CultureInfo.InvariantCulture)+" · погода: "+WorldWeatherText(S(world,"weather"))+
                    " · очередь событий: "+Rows(world,"queue").Count(),body);
                if(world["active"] is JObject active)GUILayout.Label("Сейчас: "+WorldEventText(S(active,"Kind"))+" / "+(S(active,"Phase")=="Warning"?"предупреждение":"вредная фаза")+" · осталось "+(N(active,"remaining")/1000)+" с",body);
                string reason=Field("world-operator-reason","Основание операции","",256);
                GUILayout.Label("События проходят общую очередь: предупреждение → вредная фаза. Вред получает только игрок; укрытие и специальная защита проверяются сервером.",small);
                GUILayout.BeginHorizontal();
                if(Button("admin-zone-emission","Поставить выброс"))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="Emission"});
                if(Button("admin-zone-psi","Поставить пси-бурю"))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="PsiStorm"});
                GUILayout.EndHorizontal();
                bool reform=Check("world-reform-confirm","Подтверждаю одноразовое переформирование: существующие артефакты сохраняются, новые получат устойчивые UID");
                if(Button("admin-zone-reform","Переформировать поля",reform))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="Reform"});
                string hour=Field("world-hour","Новый час суток · 0…24",F(world,"hour").ToString("F2",CultureInfo.InvariantCulture),16);
                if(Button("admin-climate-time","Установить время суток")&&DecimalValue(hour,out var hours)&&hours>=0&&hours<24)
                    WorldOperatorRequest("admin-climate",revision,reason,new JObject{["command"]="Time",["weather"]="Clear",["hour"]=hours});
                string[] weather={"Clear","Cloudy","Rain","Fog","Wind","Thunderstorm","Snow","Frost"};
                string[] weatherNames={"Ясно","Облачно","Дождь","Туман","Ветер","Гроза","Снег","Мороз"};
                int weatherIndex=I(new JObject{["value"]=GetInput("world-weather","0")},"value");weatherIndex=Math.Max(0,Math.Min(7,weatherIndex));
                for(int n=0;n<weather.Length;n++)if(Button("admin-weather-choice:"+n,(weatherIndex==n?"● ":"○ ")+weatherNames[n]))inputs["world-weather"]=n.ToString(CultureInfo.InvariantCulture);
                GUILayout.Label("Выбрано: "+weatherNames[weatherIndex]+". Погода перейдёт плавно; календарные сроки останутся прежними.",small);
                if(Button("admin-climate-weather","Начать переход погоды"))WorldOperatorRequest("admin-climate",revision,reason,new JObject{["command"]="Weather",["weather"]=weather[weatherIndex],["hour"]=0});
                if(Fold("world-profile-groups","Связанные интервалы одной ревизией"))
                {
                    WorldProfileGroup(world,revision,reason,"day","День и ночь",new[]{"climate.day.seconds","climate.night.seconds"});
                    WorldProfileGroup(world,revision,reason,"weather","Переход и интервалы погоды",new[]{"climate.transition.seconds","climate.weather.minimum.seconds","climate.weather.maximum.seconds"});
                    WorldProfileGroup(world,revision,reason,"event","Фазы и интервалы событий",new[]{"zone.warning.seconds","zone.harm.seconds","zone.emission.minimum.seconds","zone.emission.maximum.seconds","zone.psi.minimum.seconds","zone.psi.maximum.seconds"});
                    WorldProfileGroup(world,revision,reason,"detector","Поиск и проявление",new[]{"zone.detector.meters","zone.reveal.meters"});
                }
                if(Fold("world-calendar","Одноразовые события по календарю МСК"))
                {
                    string at=Field("world-calendar-at","Начало · ГГГГ-ММ-ДД ЧЧ:ММ МСК","",32);
                    GUILayout.Label("Календарь задаёт срок постановки в общую очередь. После остановки мира просроченная запись исполняется один раз; выброс и буря начинают с предупреждения.",small);
                    foreach(var command in new[]{"Emission","PsiStorm","Reform"})
                        if(Button("world-calendar-add:"+command,"Назначить: "+(command=="Emission"?"выброс":command=="PsiStorm"?"пси-буря":"переформирование"))&&
                            DateTime.TryParseExact(at,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))
                            WorldOperatorRequest("admin-zone-calendar",revision,reason,new JObject{["command"]="Add",["event"]=command,["id"]="",["at"]=new DateTimeOffset(DateTime.SpecifyKind(date,DateTimeKind.Unspecified),TimeSpan.FromHours(3)).ToUnixTimeSeconds()});
                    foreach(var entry in Rows(world,"calendar"))
                    {
                        GUILayout.Label(Date(N(entry,"at"))+" · "+WorldEventText(S(entry,"event"))+" · "+(B(entry,"completed")?"Исполнено":"Ожидает"),body);
                        if(Button("world-calendar-remove:"+S(entry,"id"),B(entry,"completed")?"Убрать исполненную запись · результат сохранится":"Удалить ожидающую запись"))
                            WorldOperatorRequest("admin-zone-calendar",revision,reason,new JObject{["command"]="Remove",["event"]="Emission",["id"]=S(entry,"id"),["at"]=0});
                    }
                }
            }
        }
        void WorldOperatorRequest(string action,long revision,string reason,JObject args)
        {args["revision"]=revision;args["reason"]=reason.Trim();Request(action,args);}
        void WorldProfileGroup(JObject world,long revision,string reason,string id,string title,string[] keys)
        {
            if(!Fold("world-profile:"+id,title))return;var values=new JObject();bool valid=true;
            foreach(string key in keys)
            {
                var d=S4ZoneClimateConfiguration.Definitions.Single(x=>x.Key==key);string current=S(world["profile"],key);
                string stamp=revision.ToString(CultureInfo.InvariantCulture);
                if(GetInput("world-profile-stamp:"+id,"")!=stamp){foreach(string reset in keys)inputs["world-value:"+reset]=S(world["profile"],reset);inputs["world-profile-stamp:"+id]=stamp;}
                string value=Field("world-value:"+key,d.Name+" · сейчас "+current+" · "+d.Minimum+"…"+d.Maximum+" "+d.Unit,current,32);
                if(DecimalValue(value,out var number))values[key]=number;else valid=false;
            }
            GUILayout.Label("После подтверждения сохранятся текущая часть суток, доли оставшихся фаз и остатки уже выданного лечения. Прошлая доза и UID не пересчитываются.",small);
            if(Button("world-profile-apply:"+id,"Применить связанные значения",valid))WorldOperatorRequest("admin-world-profile",revision,reason,new JObject{["values"]=values});
        }

        void DataEditorsView(int rights)
        {
            var editors=V(view,"dataEditors") as JObject;if(editors==null)return;
            if((rights&2)!=0&&Rows(editors,"catalog").Any()&&Fold("data-catalog","Подготовленный каталог NPC"))
            {
                var row=Choose(Rows(editors,"catalog"),ref editCatalogId,r=>S(r,"name"),"data-catalog-row");
                if(row!=null)
                {
                    string stamp=editCatalogId+":"+N(row,"rowRevision");if(stamp!=catalogEditorStamp)
                    {
                        catalogEditorStamp=stamp;foreach(var field in CatalogFields)inputs["catalog:"+field.Key]=S(row,field.Key);
                        checks["catalog:sellEnabled"]=B(row,"sellEnabled");checks["catalog:buyEnabled"]=B(row,"buyEnabled");catalogPricingMode=V(row,"dynamicPricing")?.Type==JTokenType.Null?0:B(row,"dynamicPricing")?2:1;
                    }
                    GUILayout.Label("Количество существующих вещей и остатки не пополняются этим редактором. Для фиксированных цен используется верхняя цена заданного диапазона.",body);
                    bool sells=Check("catalog:sellEnabled","Разрешить продажу NPC игрокам"),buys=Check("catalog:buyEnabled","Разрешить выкуп NPC у игроков");
                    catalogPricingMode=S2HudNavigation.SelectionGrid(catalogPricingMode,new[]{"Как настроено у NPC","Фиксированные цены","Динамические цены"},3,"catalog-pricing");
                    foreach(var field in CatalogFields)Field("catalog:"+field.Key,field.Label,S(row,field.Key),32);
                    string reason=Field("catalog:reason","Основание изменения каталога","",256);
                    if(Button("catalog-preview","Просмотреть изменения каталога"))
                    {
                        var args=new JObject{["revision"]=N(editors,"revision"),["catalogId"]=editCatalogId,["reason"]=reason.Trim(),["sellEnabled"]=sells,["buyEnabled"]=buys,["dynamicPricing"]=catalogPricingMode==0?JValue.CreateNull():new JValue(catalogPricingMode==2)};
                        var changes=new List<string>();if(B(row,"sellEnabled")!=sells)changes.Add("Продажа игрокам: "+OnOff(B(row,"sellEnabled"))+" → "+OnOff(sells));if(B(row,"buyEnabled")!=buys)changes.Add("Выкуп у игроков: "+OnOff(B(row,"buyEnabled"))+" → "+OnOff(buys));
                        int oldMode=V(row,"dynamicPricing")?.Type==JTokenType.Null?0:B(row,"dynamicPricing")?2:1;if(oldMode!=catalogPricingMode)changes.Add("Режим цены: "+PricingMode(oldMode)+" → "+PricingMode(catalogPricingMode));
                        if(ReadDataFields(CatalogFields,"catalog:",row,args,changes))PrepareDataEdit("admin-catalog","Каталог NPC · "+S(row,"name"),args,changes);
                    }
                }
            }
            if((rights&2)!=0&&B(V(V(editors,"pages"),"catalog"),"hasMore"))GUILayout.Label("Получена часть каталога из-за размера проекции. Остальные строки пока недоступны в этом окне.",body);
            if((rights&8)!=0&&Rows(editors,"quests").Any()&&Fold("data-quests","Подготовленные задания"))
            {
                var row=Choose(Rows(editors,"quests"),ref editQuestId,q=>S(q,"title"),"data-quest-row");
                if(row!=null)
                {
                    string stamp=row.ToString(Formatting.None);if(stamp!=questEditorStamp){questEditorStamp=stamp;foreach(var field in QuestFields)inputs["quest-edit:"+field.Key]=S(row,field.Key);objectiveEditorStamp="";}
                    GUILayout.Label("Меняются только подготовленные награды, доступ по уровню и количество выбранной цели. В активных заданиях сохраняется весь учтённый вклад; завершённые задания и права на их награды не меняются.",body);
                    foreach(var field in QuestFields)Field("quest-edit:"+field.Key,field.Label,S(row,field.Key),12);
                    var objective=Choose(Rows(row,"objectives"),ref editObjectiveId,o=>S(o,"title")+" · требуется "+N(o,"required"),"data-objective-row");
                    if(objective!=null)
                    {
                        string objectiveStamp=editQuestId+":"+editObjectiveId+":"+N(objective,"required");if(objectiveEditorStamp!=objectiveStamp){objectiveEditorStamp=objectiveStamp;inputs["quest-edit:objectiveRequired"]=S(objective,"required");}
                        Field("quest-edit:objectiveRequired","Требуемое количество выбранной цели",S(objective,"required"),8);
                        string reason=Field("quest-edit:reason","Основание изменения задания","",256);
                        if(Button("quest-edit-preview","Просмотреть изменения задания"))
                        {
                            var args=new JObject{["revision"]=N(editors,"revision"),["questId"]=editQuestId,["objectiveId"]=editObjectiveId,["reason"]=reason.Trim()};var changes=new List<string>();
                            if(ReadDataFields(QuestFields,"quest-edit:",row,args,changes))
                            {
                                var goalField=new DataField("objectiveRequired","Цель «"+S(objective,"title")+"»",1,1000000,true);var goalBefore=new JObject{["objectiveRequired"]=N(objective,"required")};
                                if(ReadDataFields(new[]{goalField},"quest-edit:",goalBefore,args,changes))PrepareDataEdit("admin-quest","Задание · "+S(row,"title"),args,changes);
                            }
                        }
                    }
                }
            }
            if((rights&8)!=0&&B(V(V(editors,"pages"),"quests"),"hasMore"))GUILayout.Label("Получена часть заданий из-за размера проекции. Остальные строки пока недоступны в этом окне.",body);
        }
        bool ReadDataFields(IEnumerable<DataField> fields,string prefix,JToken before,JObject args,List<string> changes)
        {
            foreach(var field in fields)
            {
                string text=GetInput(prefix+field.Key,S(before,field.Key));decimal value;
                if(field.Integer)
                {if(!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var integer)){LastMessage="В поле «"+field.Label+"» требуется целое число.";return false;}value=integer;}
                else if(!decimal.TryParse(text.Replace(',','.'),NumberStyles.Number,CultureInfo.InvariantCulture,out value)){LastMessage="В поле «"+field.Label+"» требуется число.";return false;}
                if(value<field.Minimum||value>field.Maximum){LastMessage="Поле «"+field.Label+"»: допустимо "+field.Minimum+"…"+field.Maximum+".";return false;}
                args[field.Key]=field.Integer?(JToken)new JValue((int)value):new JValue(value);
                if((decimal)V(before,field.Key)!=value)changes.Add(field.Label+": "+DataNumber((decimal)V(before,field.Key))+" → "+DataNumber(value));
            }
            return true;
        }
        void PrepareDataEdit(string action,string title,JObject args,List<string> changes)
        {
            if(S(args,"reason").Trim().Length<3){LastMessage="Укажите основание изменения длиной не менее трёх символов.";return;}
            if(changes.Count==0){LastMessage="Нет изменённых параметров для подтверждения.";return;}
            dataEditAction=action;dataEditTitle=title;dataEditConfirmation=(JObject)args.DeepClone();dataEditChanges=new List<string>(changes);dataEditOperation=Guid.NewGuid();GUI.FocusControl(null);
        }
        void ClearDataEditConfirmation(){dataEditConfirmation=null;dataEditChanges=null;dataEditOperation=Guid.Empty;}
        void DrawDataEditConfirmation()
        {
            GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label("Подтверждение изменений",heading);GUILayout.Label(dataEditTitle,heading);foreach(var change in dataEditChanges)GUILayout.Label("• "+change,body);GUILayout.Label("Основание: "+S(dataEditConfirmation,"reason"),body);
            bool fresh=N(dataEditConfirmation,"revision")==N(V(view,"dataEditors"),"revision",-1);if(!fresh)GUILayout.Label("Сведения мира изменились. Вернитесь в редактор, обновите данные и просмотрите новую разницу.",body);
            GUILayout.BeginHorizontal();if(Button("data-edit-confirm","Подтвердить и записать в аудит",fresh))Request(dataEditAction,(JObject)dataEditConfirmation.DeepClone(),dataEditOperation);if(Button("data-edit-cancel","Вернуться без изменений")){ClearDataEditConfirmation();GUI.FocusControl(null);}GUILayout.EndHorizontal();GUILayout.EndVertical();
        }
        static string DataNumber(decimal value)=>value.ToString("0.############################",CultureInfo.GetCultureInfo("ru-RU"));
        static string OnOff(bool value)=>value?"разрешено":"запрещено";
        static string PricingMode(int value)=>value==0?"настройка NPC":value==1?"фиксированные":"динамические";

        void OnGUI()
        {
            if(Game==null||Game.IsDedicated)return;
            using(S3LegacyGuiTheme.Apply())DrawLegacyOverlays();
        }
        void DrawLegacyOverlays()
        {
            Styles();var player=Game.LocalPlayer;
            if(Game.Presentation?.IsActive!=true&&miniMap&&player!=null&&!BlocksControl&&!(Game.Presentation?.BlocksInput??false)&&!(Game.GetComponent<S2Hud>()?.Open??false))
            {
                Rect map=new Rect(Screen.width-205,90,190,160);DrawMap(map,true);var destination=Destination();float yaw=player.transform.eulerAngles.y;
                string label=Compass(yaw)+" "+Mathf.RoundToInt(yaw)+"°";
                if(destination!=null){var position=player.transform.position;float bearing=Mathf.Atan2(F(destination,"x")-position.x,F(destination,"z")-position.z)*Mathf.Rad2Deg;label+=" · цель "+Compass(bearing)+" "+DistanceTo(F(destination,"x"),F(destination,"z"));}GUI.Label(new Rect(Screen.width-270,254,255,46),label,body);
            }
            var mandatory=Rows("warnings").Where(w=>B(w,"blocks")).ToList();var notice=Rows("warnings").FirstOrDefault(w=>!B(w,"blocks"));
            if(mandatory.Count>0)
            {
                int oldDepth=GUI.depth;bool oldEnabled=GUI.enabled;Color oldColor=GUI.color;GUI.depth=-200;GUI.enabled=true;GUI.color=S3LegacyGuiTheme.Overlay;GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);GUI.color=oldColor;
                float width=Mathf.Min(680,Screen.width-24),height=Mathf.Min(460,Screen.height-30);Rect panel=new Rect((Screen.width-width)/2,(Screen.height-height)/2,width,height);
                GUILayout.BeginArea(panel,GUI.skin.box);GUILayout.Label("ВАЖНО · ХРАНЕНИЕ НА АУКЦИОНЕ",S3LegacyGuiTheme.WarningHeading);GUILayout.Label("Дождитесь подтверждения мира. Управление откроется после сохранения доставки этого предупреждения.",body);
                var scroll=GetScroll("warnings");scroll=GUILayout.BeginScrollView(scroll);foreach(var warning in mandatory){GUILayout.Label(S(warning,"message"),body);if(Event.current.type==EventType.Repaint&&Application.isFocused){paintedWarnings.Add(WarningKey(warning));
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
                    ObserveDiagnosticWarningRepaint(warning);
#endif
                }}GUILayout.EndScrollView();scrolls["warnings"]=scroll;
                GUILayout.FlexibleSpace();GUILayout.Label(deliveries.Count>0?"Мир сохраняет доставку…":"Подготавливаем подтверждение доставки…",small);GUILayout.EndArea();GUI.enabled=oldEnabled;GUI.depth=oldDepth;GUI.color=oldColor;
            }
            else if(notice!=null)
            {
                Rect panel=new Rect(Mathf.Max(12,Screen.width-450),Mathf.Max(12,Screen.height-180),Mathf.Min(435,Screen.width-24),160);GUILayout.BeginArea(panel,GUI.skin.box);GUILayout.Label("Аукцион · хранение",heading);GUILayout.Label(S(notice,"message"),body);GUILayout.EndArea();if(Event.current.type==EventType.Repaint&&Application.isFocused){paintedWarnings.Add(WarningKey(notice));
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
                    ObserveDiagnosticWarningRepaint(notice);
#endif
                }
            }
        }
        void DrawMap(Rect rect,bool compact)
        {
            if(Event.current.type!=EventType.Repaint)return;Color old=GUI.color;GUI.color=new Color(.055f,.09f,.10f,.97f);GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=old;
            drawingMapBounds=OwnerMapBounds();
            Rect content=new Rect(rect.x+10,rect.y+10,rect.width-20,rect.height-20);
            if(V(V(view,"map"),"bounds")==null){Vector2 roadA=Project(content,0,0),roadB=Project(content,0,400);Line(roadA,roadB,new Color(.45f,.42f,.30f),3);}
            var map=V(view,"map");long mapNow=OwnerMapNow();
            foreach(var zone in Rows(map,"nlrZones").Where(z=>N(z,"active")<=mapNow&&N(z,"expires")>mapNow))
            {OwnerNlrBoundary(content,zone,new Color(.85f,.36f,.28f),false);Dot(content,F(zone,"x"),F(zone,"z"),new Color(.85f,.36f,.28f),compact?"":"NLR · "+OwnerMapTime(N(zone,"expires")-mapNow),3);}
            var death=V(map,"lastDeath");
            if(death is JObject&&(S(death,"state")=="pending"||N(death,"expires")<=mapNow))
                OwnerNlrBoundary(content,death,S(death,"state")=="pending"?new Color(.87f,.69f,.38f):new Color(.55f,.55f,.51f),true);
            foreach(var place in Rows(V(view,"map"),"places"))Dot(content,F(place,"x"),F(place,"z"),new Color(.85f,.77f,.45f),compact?"":S(place,"name"),5);
            foreach(var note in Rows(V(view,"map"),"notes"))Dot(content,F(note,"x"),F(note,"z"),new Color(.95f,.75f,.25f),compact?"":S(note,"text"),4);
            foreach(var mark in Rows(V(view,"map"),"groupMarks"))Dot(content,F(mark,"x"),F(mark,"z"),new Color(.35f,.8f,.65f),compact?"":S(mark,"text"),4);
            foreach(var member in Rows(V(view,"map"),"members"))Dot(content,F(member,"x"),F(member,"z"),new Color(.35f,.7f,.95f),compact?"":S(member,"callsign"),3);
            if(death is JObject)Dot(content,F(death,"x"),F(death,"z"),new Color(.97f,.81f,.65f),compact?"†":"† Последняя смерть · "+OwnerNlrStatus(death,mapNow),7);
            if(Game?.LocalPlayer!=null){var p=Game.LocalPlayer.transform.position;Dot(content,p.x,p.z,Color.white,compact?"":"Вы",6);var target=Destination();if(target!=null)Line(Project(content,p.x,p.z),Project(content,F(target,"x"),F(target,"z")),new Color(.95f,.7f,.2f,.8f),1);}
            GUI.Label(new Rect(rect.x+6,rect.y+2,22,22),"С",small);GUI.color=old;
        }
        Vector4 MapBounds()
        {
            var b=V(V(view,"map"),"bounds");if(b==null)return new Vector4(-100,100,-40,440);
            var result=new Vector4(F(b,"minX"),F(b,"maxX"),F(b,"minZ"),F(b,"maxZ"));
            return float.IsFinite(result.x)&&float.IsFinite(result.y)&&float.IsFinite(result.z)&&float.IsFinite(result.w)&&result.y>result.x&&result.w>result.z?result:new Vector4(-100,100,-40,440);
        }
        long OwnerMapNow()
        {
            ownerMapUnix=Math.Max(N(V(view,"map"),"updated"),ownerMapUnix+Math.Max(0,Time.unscaledTime-ownerMapSample));
            ownerMapSample=Time.unscaledTime;return (long)ownerMapUnix;
        }
        static string OwnerMapTime(long seconds){seconds=Math.Max(0,seconds);return (seconds/60).ToString("00",CultureInfo.InvariantCulture)+":"+(seconds%60).ToString("00",CultureInfo.InvariantCulture);}
        static string MapCoordinates(JToken point)=>F(point,"x").ToString("0",CultureInfo.InvariantCulture)+", "+F(point,"z").ToString("0",CultureInfo.InvariantCulture);
        static string OwnerNlrStatus(JToken death,long now)=>S(death,"state")=="pending"?"NLR начнётся после возрождения":N(death,"expires")>now?"осталось "+OwnerMapTime(N(death,"expires")-now):"NLR истёк";
        Vector4 OwnerMapBounds()
        {
            var bounds=MapBounds();var map=V(view,"map");long now=OwnerMapNow();
            ExpandOwnerMapBounds(ref bounds,V(map,"lastDeath"));
            foreach(var zone in Rows(map,"nlrZones").Where(z=>N(z,"active")<=now&&N(z,"expires")>now))ExpandOwnerMapBounds(ref bounds,zone);
            return bounds;
        }
        static void ExpandOwnerMapBounds(ref Vector4 bounds,JToken point)
        {
            if(!(point is JObject))return;float x=F(point,"x"),z=F(point,"z"),radius=F(point,"radius");
            if(!float.IsFinite(x)||!float.IsFinite(z)||!float.IsFinite(radius)||radius<=0||radius>300)return;
            bounds.x=Mathf.Min(bounds.x,x-radius);bounds.y=Mathf.Max(bounds.y,x+radius);bounds.z=Mathf.Min(bounds.z,z-radius);bounds.w=Mathf.Max(bounds.w,z+radius);
        }
        void OwnerNlrBoundary(Rect rect,JToken zone,Color colour,bool dashed)
        {
            float radius=F(zone,"radius");if(!float.IsFinite(radius)||radius<=0||radius>300)return;
            const int segments=96;Vector2 previous=Project(rect,F(zone,"x")+radius,F(zone,"z"));
            for(int i=1;i<=segments;i++)
            {float angle=i*Mathf.PI*2/segments;var next=Project(rect,F(zone,"x")+Mathf.Cos(angle)*radius,F(zone,"z")+Mathf.Sin(angle)*radius);if(!dashed||i%4<2)Line(previous,next,colour,1.5f);previous=next;}
        }
        Vector2 Project(Rect rect,float x,float z){var b=drawingMapBounds;return new Vector2(rect.x+Mathf.InverseLerp(b.x,b.y,x)*rect.width,rect.y+(1-Mathf.InverseLerp(b.z,b.w,z))*rect.height);}
        void Dot(Rect rect,float x,float z,Color color,string label,float size)
        {
            var bounds=drawingMapBounds;if(x<bounds.x||x>bounds.y||z<bounds.z||z>bounds.w)return;var p=Project(rect,x,z);Color old=GUI.color;GUI.color=color;GUI.DrawTexture(new Rect(p.x-size/2,p.y-size/2,size,size),Texture2D.whiteTexture);GUI.color=old;if(label.Length>0)GUI.Label(new Rect(Mathf.Clamp(p.x+7,rect.x,Mathf.Max(rect.x,rect.xMax-180)),Mathf.Clamp(p.y-10,rect.y,Mathf.Max(rect.y,rect.yMax-25)),180,25),label,small);
        }
        static void Line(Vector2 a,Vector2 b,Color color,float width)
        {
            var previous=GUI.matrix;Color previousColor=GUI.color;GUI.color=color;float angle=Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg;GUIUtility.RotateAroundPivot(angle,a);GUI.DrawTexture(new Rect(a.x,a.y-width/2,Vector2.Distance(a,b),width),Texture2D.whiteTexture);GUI.matrix=previous;GUI.color=previousColor;
        }
        JToken Destination(){var notes=Rows(V(view,"map"),"notes").Concat(Rows(V(view,"map"),"groupMarks")).ToList();return notes.FirstOrDefault(n=>S(n,"id")==destinationId)??notes.FirstOrDefault(n=>B(n,"destination"));}
        void Styles()
        {
            int size=Mathf.Clamp(S2Controls.Current.FontSize,12,24);if(heading!=null&&body.fontSize==size)return;heading=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,fontSize=size+3,wordWrap=true,richText=false};body=new GUIStyle(GUI.skin.label){fontSize=size,wordWrap=true,richText=false};small=new GUIStyle(body){fontSize=Mathf.Max(12,size-2)};small.normal.textColor=S3LegacyGuiTheme.Muted;
        }
        void Title(string text){GUILayout.Space(10);GUILayout.Label(text,heading);}
        bool Button(string key,string text,bool enabled=true)
        {bool before=GUI.enabled;GUI.enabled=before&&enabled;bool result=S2HudNavigation.ButtonWithKey("s3:"+key,text);GUI.enabled=before;return result;}
        bool Fold(string key,string text,bool initial=false)
        {if(!folds.TryGetValue(key,out var open))open=initial;if(Button("fold:"+key,(open?"▾ ":"▸ ")+text))open=!open;folds[key]=open;return open;}
        bool Check(string key,string text)
        {checks.TryGetValue(key,out var value);bool next=S2HudNavigation.Toggle(value,text);checks[key]=next;return next;}
        string Field(string key,string label,string initial,int maximum)
        {
            GUILayout.Label(label,small);string control="S2TextS3:"+key;GUI.SetNextControlName(control);string value=GUILayout.TextField(GetInput(key,initial),maximum);inputs[key]=value;
            if(Button("edit:"+key,"Ввести: "+label))GUI.FocusControl(control);return value;
        }
        string GetInput(string key,string fallback){if(!inputs.TryGetValue(key,out var value)){value=fallback??"";inputs[key]=value;}return value;}
        int GetChoice(string key,int fallback){return int.TryParse(GetInput(key,fallback.ToString(CultureInfo.InvariantCulture)),out var result)?result:fallback;}
        Vector2 GetScroll(string key)=>scrolls.TryGetValue(key,out var value)?value:Vector2.zero;
        JToken Choose(IEnumerable<JToken> source,ref string selection,Func<JToken,string> label,string prefix,string identity="id")
        {
            var all=source.ToList();if(all.Count==0){selection="";return null;}string chosen=selection;if(!all.Any(x=>S(x,identity)==chosen))chosen=S(all[0],identity);
            const int size=12;int pages=(all.Count+size-1)/size,page=Mathf.Clamp(GetChoice("page:"+prefix,0),0,pages-1);
            if(pages>1){GUILayout.BeginHorizontal();if(Button(prefix+":previous","←",page>0))page--;GUILayout.Label("Страница "+(page+1)+" / "+pages,small);if(Button(prefix+":next","→",page+1<pages))page++;GUILayout.EndHorizontal();}inputs["page:"+prefix]=page.ToString(CultureInfo.InvariantCulture);
            foreach(var item in all.Skip(page*size).Take(size)){string id=S(item,identity);if(Button(prefix+":"+id,(chosen==id?"● ":"")+label(item)))chosen=id;}
            selection=chosen;return all.FirstOrDefault(x=>S(x,identity)==chosen);
        }
        void Inventory(ref string selection,string key)
        {
            if(Game?.LocalPlayer==null){selection="";GUILayout.Label("Инвентарь ещё загружается.",body);return;}
            var all=Game.LocalPlayer.ItemViews.Where(i=>string.IsNullOrEmpty(i.Parent.ToString())||i.Parent.ToString()==Guid.Empty.ToString("D")).ToList();
            if(all.Count==0){selection="";GUILayout.Label("Нет доступных вещей.",body);return;}
            string chosen=selection;if(!all.Any(i=>i.Id.ToString()==chosen))chosen=all[0].Id.ToString();selection=chosen;
            if(!Fold("inventory:"+key,"Выбранная вещь: "+S2Hud.Name((S1ItemTemplate)all.First(i=>i.Id.ToString()==chosen).Template),false))return;
            foreach(var item in all)if(Button("inventory:"+key+":"+item.Id,(selection==item.Id.ToString()?"● ":"")+S2Hud.Name((S1ItemTemplate)item.Template)+" ×"+item.Quantity+" · состояние "+item.Condition.ToString("F0")+"/"+item.Maximum.ToString("F0")))selection=item.Id.ToString();
        }
        int Rights(int value,int[] bits,string[] names,string key)
        {for(int n=0;n<bits.Length;n++){bool enabled=(value&bits[n])!=0;bool next=S2HudNavigation.Toggle(enabled,names[n]);if(next)value|=bits[n];else value&=~bits[n];}return value;}
        bool Positive(string text,out int value){if(int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value>0)return true;LastMessage="Введите положительное целое число в допустимом денежном диапазоне.";return false;}
        bool Nonnegative(string text,out int value){if(int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value>=0)return true;LastMessage="Введите целое число от нуля в допустимом диапазоне.";return false;}
        bool Coordinate(string text,float minimum,float maximum,out float value)
        {if(float.TryParse(text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!float.IsNaN(value)&&!float.IsInfinity(value)&&value>=minimum&&value<=maximum)return true;LastMessage="Координата должна находиться в пределах показанной карты.";return false;}
        bool DecimalValue(string text,out decimal value){if(decimal.TryParse(text.Replace(',','.'),NumberStyles.Number,CultureInfo.InvariantCulture,out value))return true;LastMessage="Введите число. Дробную часть можно отделить запятой или точкой.";return false;}
        IEnumerable<JToken> Rows(string name)=>Rows(view,name);
        static IEnumerable<JToken> Rows(JToken value,string name)=>V(value,name) is JArray rows?rows.Where(r=>r is JObject):Enumerable.Empty<JToken>();
        static JToken V(JToken value,string key)=>(value as JObject)?.GetValue(key,StringComparison.OrdinalIgnoreCase);
        static string S(JToken value,string key){var token=V(value,key);return token==null||token.Type==JTokenType.Null?"":token.Type==JTokenType.String?(string)token:token.Type==JTokenType.Integer||token.Type==JTokenType.Float||token.Type==JTokenType.Boolean?token.ToString():"";}
        static long N(JToken value,string key,long fallback=0)=>long.TryParse(S(value,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out var result)?result:fallback;
        static int I(JToken value,string key,int fallback=0){long number=N(value,key,fallback);return number>=int.MinValue&&number<=int.MaxValue?(int)number:fallback;}
        static float F(JToken value,string key)=>float.TryParse(S(value,key),NumberStyles.Float,CultureInfo.InvariantCulture,out var result)&&!float.IsNaN(result)&&!float.IsInfinity(result)?result:0;
        static bool B(JToken value,string key)=>bool.TryParse(S(value,key),out var result)?result:N(value,key)!=0;
        static string Money(long value)=>value.ToString("N0",CultureInfo.GetCultureInfo("ru-RU"))+" ₽";
        static string Weight(long grams)=>(grams/1000m).ToString("0.##",CultureInfo.GetCultureInfo("ru-RU"))+" кг";
        static string Date(long unix){if(unix<=0)return "—";try{return DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime().ToString("dd.MM HH:mm",CultureInfo.GetCultureInfo("ru-RU"));}catch(ArgumentOutOfRangeException){return "уточняется";}}
        string DistanceTo(float x,float z){if(Game?.LocalPlayer==null)return "";var p=Game.LocalPlayer.transform.position;float distance=Vector2.Distance(new Vector2(p.x,p.z),new Vector2(x,z));return distance<1000?Mathf.RoundToInt(distance)+" м":(distance/1000).ToString("F1",CultureInfo.GetCultureInfo("ru-RU"))+" км";}
        static string Compass(float yaw)=>new[]{"С","СВ","В","ЮВ","Ю","ЮЗ","З","СЗ"}[Mathf.RoundToInt(Mathf.Repeat(yaw,360)/45)%8];
        static string WarningKey(JToken value)=>S(value,"lot")+":"+S(value,"kind")+":"+S(value,"token");
        static string ItemName(string value){if(Enum.TryParse(value,out S1ItemTemplate template)&&Enum.IsDefined(typeof(S1ItemTemplate),template))return S2Hud.Name(template);return value.Length==0?"Часть сборки":Visible(value);}
        static string AuctionState(JToken lot)=>I(lot,"status")==1?"ожидает выдачи":I(lot,"kind")==0?"фиксированная цена":"торги";
        static string QuestState(JToken run){string value=S(run,"status");return value=="1"||value=="Completed"?"завершено":value=="2"||value=="Failed"?"не выполнено":"в работе";}
        static string KindName(string value)=>value=="1"||value=="Squad"?"отряд":"группировка";
        static string RecruitmentName(string value)=>value=="2"||value=="Open"?"открытый набор":value=="1"||value=="Application"?"по заявкам":"по приглашениям";
        static bool IsOpen(JToken group)=>S(group,"recruitment")=="2"||S(group,"recruitment")=="Open";
        static string RankName(JToken group,string rank)=>Rows(group,"ranks").Where(r=>S(r,"id")==rank).Select(r=>S(r,"name")).FirstOrDefault()??"Участник";
        static string ContainerCommand(string kind,bool deposit){string suffix=kind=="1"||kind=="Warehouse"?"Warehouse":kind=="2"||kind=="Cupboard"?"Cupboard":"Personal";return(deposit?"Deposit":"Withdraw")+suffix;}
        string AuditAction(string text)
        {const string prefix="Настройка: ";if(text.StartsWith(prefix,StringComparison.Ordinal)){string key=text.Substring(prefix.Length);return Rows(V(view,"settings"),"entries").Where(e=>S(e,"key")==key).Select(e=>S(e,"name")).FirstOrDefault()??"Настройка мира";}return Visible(text);}
        static string AuditValue(string text)
        {
            if(text.IndexOf('{')>=0||text.IndexOf('[')>=0)return "состояние обновлено";
            if(Enum.TryParse(text,out S3WorldPermission rights)&&!long.TryParse(text,out _))return rights==S3WorldPermission.None?"нет локальных прав":string.Join(", ",WorldBits.Select((bit,index)=>new{bit,index}).Where(pair=>((int)rights&pair.bit)!=0).Select(pair=>WorldRights[pair.index]));
            return Visible(text);
        }
        static string Visible(string text){if(string.IsNullOrWhiteSpace(text))return "—";if(Guid.TryParse(text,out _))return "участник мира";return text.Length>300?text.Substring(0,300)+"…":text;}
        static string HumanError(string text)
        {
            bool technical=text.IndexOf("S1_",StringComparison.Ordinal)>=0||text.IndexOf("S2_",StringComparison.Ordinal)>=0||text.IndexOf("S3_",StringComparison.Ordinal)>=0||text.IndexOf("Exception",StringComparison.Ordinal)>=0;
            if(technical){int colon=text.IndexOf(':');if(colon>=0){string explanation=text.Substring(colon+1).Trim();if(explanation.Any(c=>c>='А'&&c<='я'||c=='ё'||c=='Ё'))return Visible(explanation);}}
            if(technical||!text.Any(c=>c>='А'&&c<='я'||c=='ё'||c=='Ё'))return "Мир отклонил действие. Обновите сведения, проверьте доступ, состояние персонажа и условия операции.";
            return Visible(text);
        }
    }
}
