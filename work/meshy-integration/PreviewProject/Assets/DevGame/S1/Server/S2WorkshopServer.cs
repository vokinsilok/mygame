using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        Guid MaterialUid(Session s,S1ItemTemplate type,int count)
        {
            if(count==0)return Guid.Empty;
            var item=s.State.Items.FirstOrDefault(i=>i.Template==type&&i.ParentId==Guid.Empty&&i.Quantity>=count);
            if(item==null)throw new InvalidOperationException("Недостаточно материала: "+type);
            return item.Id;
        }
        double PrepareWorkshopJob(Session s,S2ActionJob job)
        {
            if(job.Action==S2Action.Repair){
                job.FieldRifle=s.State.RifleId;job.FieldMetal=MaterialUid(s,S1ItemTemplate.Metal,1);
                S2Rules.ProposeFieldRepair(s.State,job.FieldRifle,job.Item,job.FieldMetal);
                return S2Catalog.RepairDuration(s.State.Skills.RepairXp);
            }
            if(!S3RepairTableAvailable(s,job,true))
                throw new InvalidOperationException("Подойдите к оборудованному рабочему месту");
            if(job.Action==S2Action.ProcessNutrition){
                S2Rules.ProposeProcessNutrition(s.State,job.Item,new S2MedicalContext{StationValidated=true});return 5;
            }
            if(job.Action==S2Action.CraftMedkit){
                var recipe=S2RecipeCatalog.Definition(S2CraftRecipe.Medkit);
                job.RecipePlan=S2Rules.StartRecipe(s.State,recipe.Recipe,MaterialUid(s,S1ItemTemplate.Cloth,recipe.ClothCount),MaterialUid(s,S1ItemTemplate.Metal,recipe.MetalCount),job.Result);
                return job.RecipePlan.DurationSeconds;
            }
            if(Time.realtimeSinceStartupAsDouble>s.WorkbenchWindowUntil)throw new InvalidOperationException("Откройте вкладку изготовления и ремонта");
            var target=s.State.Items.SingleOrDefault(i=>i.Id==job.Item);
            if(target==null)throw new InvalidOperationException("Выберите вещь для ремонта");
            var variant=S2RepairCatalog.Variant(target.Template);
            job.RepairPlan=S2Rules.StartProfessionalRepair(s.State,target.Id,s.State.HandsId,
                MaterialUid(s,S1ItemTemplate.Cloth,S2RepairCatalog.MaterialCount(variant.ClothCount,s.State.Skills.RepairXp)),
                MaterialUid(s,S1ItemTemplate.Metal,S2RepairCatalog.MaterialCount(variant.MetalCount,s.State.Skills.RepairXp)));
            return job.RepairPlan.DurationSeconds;
        }
        async Task ReserveRecipe(Session s,S2ActionJob job)
        {
            s.Busy=true;
            try {
                var previous=await store.LoadWorldOperationAsync(worldId,job.Operation,lifetime.Token);
                if(previous!=null){ValidateSurvivalReceipt(previous,s,job);Say(s,"Операция уже сохранена");return;}
                if(!S3RepairTableAvailable(s,job,false))throw new InvalidOperationException("Рабочее место стало недоступно");
                var reserved=s.State.Copy();
                // Format4 хранит durable задачу/ткань/результат; второй UID закреплён тем же единственным session job.
                // После reconnect/restart PrepareCharacter отменяет незавершённый резерв до допуска действий.
                reserved.Craft=new S2CraftJob{Id=job.Request,IngredientId=job.RecipePlan.ClothUid,ResultId=job.Result};
                await WriteSurvivor(s,reserved,job.Operation,"Материалы закреплены; изготовление меднабора",job);
                job.Operation=S1InventoryCatalog.DeterministicId(job.Operation,"complete");
                if(s.Closing){await CancelSurvivalJob(s,job);return;}
                job.Due=Time.realtimeSinceStartupAsDouble+job.RecipePlan.DurationSeconds;s.SurvivalJob=job;
                s.Player.ActionDuration.Value=job.RecipePlan.DurationSeconds;
                s.Player.ActionEnds.Value=(float)(game.Network.ServerTime.Time+job.RecipePlan.DurationSeconds);
            } catch(InvalidOperationException error){Say(s,error.Message);}
            catch(Exception){Close(s.Player.OwnerClientId,s);}
            finally{s.Busy=false;}
        }
        async Task ReservePaidRepair(Session s,S2ActionJob job,double duration)
        {
            s.Busy=true;
            try{
                var previous=await store.LoadWorldOperationAsync(worldId,job.Operation,lifetime.Token);
                if(previous!=null){ValidateSurvivalReceipt(previous,s,job);Say(s,"Операция уже сохранена");return;}
                if(!S3RepairTableAvailable(s,job,false))throw new InvalidOperationException("Оплаченный ремонтный стол недоступен");
                await WriteSurvivor(s,s.State.Copy(),job.Operation,"Ремонтное место закреплено; материалы пока не расходуются",job);
                job.Operation=S1InventoryCatalog.DeterministicId(job.Operation,"complete");if(s.Closing){await CancelSurvivalJob(s,job);return;}job.Due=Time.realtimeSinceStartupAsDouble+duration;s.SurvivalJob=job;
                s.Player.ActionDuration.Value=(float)duration;s.Player.ActionEnds.Value=(float)(game.Network.ServerTime.Time+duration);
            }catch(InvalidOperationException error){Say(s,error.Message);}
            catch(Exception){Close(s.Player.OwnerClientId,s);}
            finally{s.Busy=false;}
        }
        ExpeditionState FinishRecipe(Session s,S2ActionJob job,ExpeditionState state)
        {
            if(!S3RepairTableAvailable(s,job,false)||state.Craft==null||state.Craft.Id!=job.Request||state.Craft.IngredientId!=job.RecipePlan.ClothUid||state.Craft.ResultId!=job.Result)
                throw new InvalidOperationException("Резерв или рабочее место недоступны");
            state.Craft=null;return S2Rules.CompleteRecipe(state,job.RecipePlan);
        }
        Vector3 ArrivalPosition(Session s,ulong choice)
        {
            if(!s.Player.ArrivalSelectionAllowed.Value||s.State.Vitals.Life==S2LifeState.Dead)throw new InvalidOperationException("Выбор входа уже завершён");
            if(choice==0)return s.Player.transform.position;
            var candidates=new[]{game.spawnA.position,new Vector3(0,.2f,380)};
            if(choice<1||choice>2)throw new InvalidOperationException("Неизвестная точка входа");
            var selected=candidates[choice-1];long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if(s.State.NlrZones.Any(z=>now<z.ExpiresUnixSeconds&&Vector3.Distance(selected,new Vector3(z.X,z.Y,z.Z))<310))
                throw new InvalidOperationException("Точка находится в активной запретной зоне");
            return selected;
        }
    }
}
