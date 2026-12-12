using System;
using System.Collections.Generic;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
namespace DevGame.S3.Presentation
{
    public sealed class S4WorldResourceClientBridge:MonoBehaviour
    {
        S1Game game;S3Hud hud;S4WorldResourceMenuView view;string scope="",selected="",notice="";JObject current;JArray nearby=new JArray();float nextPoll;string waterCompletion="";bool waterAwait,completionReplayNeeded;
        sealed class Request{internal Guid Id;internal string Action;internal JObject Args;internal float Sent;internal bool Retry;}
        Request pending;
        public bool IsOpen=>view!=null&&view.IsOpen;
        public void Initialize(S1Game source,RectTransform canvas,TMP_FontAsset font,Action close)
        {game=source;view=new S4WorldResourceMenuView(canvas,font,close,Nearby);Observe();}
        public void Show(){Observe();if(scope.Length==0)return;view.Show();if(waterAwait&&selected.Length>0)BeginRequest("resource-window",new JObject{["source"]=selected});else Nearby();}
        public void Close(){view?.Close();}
        void Observe()
        {
            var next=game?.GetComponent<S3Hud>();if(next!=hud){if(hud!=null)hud.ResponseReceived-=Receive;hud=next;if(hud!=null)hud.ResponseReceived+=Receive;}
            var p=game?.LocalPlayer;string owner=p!=null&&p.IsSpawned&&p.IsOwner&&p.Avatar.Ready.Value&&p.Life.Value==(int)S2LifeState.Conscious&&!game.S3Blocking?hud?.OwnerProfileScope(p)??"":"";
            string now=owner.Length==0?"":owner+":"+p.Avatar.NetworkObjectId;
            if(now==scope)return;if(pending!=null)hud?.CancelRequest(pending.Id);scope=now;pending=null;selected="";waterCompletion="";waterAwait=false;completionReplayNeeded=false;current=null;nearby=new JArray();view?.Close();
        }
        void Update()
        {
            Observe();if(pending!=null&&!pending.Retry&&Time.unscaledTime-pending.Sent>=5)Send();
            if(!IsOpen)return;
            if(completionReplayNeeded&&pending==null){completionReplayNeeded=false;StartCompletionReplay();}
            if(pending==null&&Time.unscaledTime>=nextPoll){nextPoll=Time.unscaledTime+2;if(selected.Length>0)BeginRequest("resource-window",new JObject{["source"]=selected});else BeginRequest("resource-nearby",new JObject());}
            Paint();
        }
        void Nearby(){if(pending!=null)return;selected="";current=null;BeginRequest("resource-nearby",new JObject());}
        void BeginRequest(string action,JObject args)
        {if(pending!=null||scope.Length==0)return;pending=new Request{Id=Guid.NewGuid(),Action=action,Args=(JObject)args.DeepClone()};Send();}
        void Send(){if(pending==null||hud==null)return;pending.Sent=Time.unscaledTime;pending.Retry=false;hud.Request(pending.Action,(JObject)pending.Args.DeepClone(),pending.Id);}
        void OpenSource(string id,bool water)
        {if(pending!=null||waterAwait)return;selected=id;current=null;BeginRequest("resource-open",new JObject{["source"]=id});if(water&&pending!=null){waterCompletion=S1InventoryCatalog.DeterministicId(pending.Id,"s4-water-complete").ToString("D");waterAwait=true;}}
        void Receive(JObject msg)
        {
            Observe();bool water=(string)msg["operation"]==waterCompletion&&waterCompletion.Length>0;bool match=pending!=null&&(string)msg["operation"]==pending.Id.ToString("D");var detail=msg["detail"]?["resources"] as JObject;
            if(!match&&!water&&(detail==null||!IsOpen||(string)detail["source"]!=selected))return;
            if((match||water)&&!string.IsNullOrEmpty((string)msg["error"]))
            {
                notice=(string)msg["error"];current=null;
                bool retry=((string)msg["worldEdit"]?["outcome"]??"").IndexOf("Retry",StringComparison.OrdinalIgnoreCase)>=0;
                if(match){if(retry)pending.Retry=true;else{pending=null;waterAwait=false;}}if(water&&!retry)waterAwait=false;
                Paint();return;
            }
            if(water){waterAwait=false;completionReplayNeeded=false;notice=(string)msg["message"]??"";}
            if(match){if(pending.Action=="resource-cancel")waterAwait=false;if(pending.Action!="resource-window"&&pending.Action!="resource-nearby")notice=(string)msg["message"]??"";pending=null;}
            if(detail!=null){current=(JObject)detail.DeepClone();if((string)detail["kind"]=="nearby"){nearby=detail["sources"] as JArray??new JArray();selected="";}else if((bool?)detail["legacy"]==true){selected="";current=null;}else if(detail["source"]!=null)selected=(string)detail["source"];}
            if(((string)detail?["kind"]=="opened"||(string)detail?["kind"]=="stock")&&(bool?)detail?["water"]==true&&waterAwait&&waterCompletion.Length>0&&pending==null)
                completionReplayNeeded=true;
            nextPoll=Time.unscaledTime+1;Paint();
        }
        void StartCompletionReplay()
        {if(pending!=null)return;pending=new Request{Id=Guid.Parse(waterCompletion),Action="resource-water-complete",Args=new JObject{["source"]=selected}};Send();}
        void Paint()
        {
            if(!IsOpen)return;var rows=new List<S4WorldResourceMenuView.Row>();var items=new List<S4WorldResourceMenuView.Row>();
            foreach(var entry in nearby){string id=(string)entry["id"];bool close=(bool?)entry["near"]==true,water=(bool?)entry["water"]==true;rows.Add(new S4WorldResourceMenuView.Row{Text=(string)entry["name"]+" · "+(string)entry["distance"]+" м",Enabled=close&&pending==null&&!waterAwait,Click=()=>OpenSource(id,water)});}
            if(rows.Count==0)rows.Add(new S4WorldResourceMenuView.Row{Text="Рядом нет источников. Ищите ящики и насосы у отмеченных мест."});
            string kind=(string)current?["kind"];
            if(kind=="holding")items.Add(new S4WorldResourceMenuView.Row{Text="Оставайтесь у источника. До завершения: "+Math.Ceiling(((long?)current["remaining_ms"]??0)/1000d)+" с"});
            else if(kind=="stock")
            {
                bool water=(bool?)current["water"]==true;items.Add(new S4WorldResourceMenuView.Row{Text=(string)current["name"]+"\nОбщий запас; пополнение каждые30рабочих минут. Остатки сохраняются."});
                if(water)items.Add(new S4WorldResourceMenuView.Row{Text=waterAwait?"Сбор воды ещё подтверждается":"Собрать ещё воду",Enabled=pending==null&&!waterAwait,Click=()=>OpenSource(selected,true)});
                foreach(var entry in current["items"] as JArray??new JArray())
                {string id=(string)entry["id"];long rev=(long?)current["revision"]??-1;items.Add(new S4WorldResourceMenuView.Row{Text=(string)entry["name"]+" ×"+(string)entry["quantity"]+((bool?)entry["contaminated"]==true?" · требуется обработка":""),Enabled=pending==null,Click=()=>BeginRequest("resource-take",new JObject{["source"]=selected,["revision"]=rev,["item"]=id})});}
                if(!water&&(current["items"] as JArray)?.Count==0)items.Add(new S4WorldResourceMenuView.Row{Text="Пока пусто. Окно обновляется, можно дождаться пополнения."});
            }
            else items.Add(new S4WorldResourceMenuView.Row{Text="Подойдите к ящику или насосу и выберите источник слева. Обыск прервётся при отходе или ранении."});
            if(selected.Length>0)items.Add(new S4WorldResourceMenuView.Row{Text="Прервать / закрыть источник",Enabled=pending==null,Click=()=>{selected="";current=null;BeginRequest("resource-cancel",new JObject());}});
            if(pending?.Retry==true)items.Add(new S4WorldResourceMenuView.Row{Text="Уточнить результат прежнего действия",Click=Send});
            view.Render(pending!=null&&!pending.Retry?"Ожидаем ответ…":notice,rows,items,selected+":"+((string)current?["revision"]??""));
        }
        void OnDestroy(){if(hud!=null)hud.ResponseReceived-=Receive;view?.Dispose();}
    }
}
