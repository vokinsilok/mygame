using System;
using System.IO;
using System.Linq;
namespace DevGame.S1
{
    public static class S2RadioCatalog
    {
        // BAL-070: кГц; 30,00–80,00 МГц, шаг0,01МГц=10кГц.
        public const int MinFrequencyKhz=30000,MaxFrequencyKhz=80000,FrequencyStepKhz=10,RadiusMetres=3000,Price=120;
        public const float ReceiveSeconds=7200,TransmitSeconds=1800;
    }
    public sealed partial class ExpeditionState
    {
        public bool RadioActive;
        public int RadioFrequencyKhz=S2RadioCatalog.MinFrequencyKhz;
        public Guid RadioItemId;
        private S1InventoryItem RadioBattery=>items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Battery&&i.ParentId==(RadioItemId!=Guid.Empty?RadioItemId:items.FirstOrDefault(r=>r.Template==S1ItemTemplate.Radio)?.Id??Guid.Empty));
        // Оставшееся время приёма; передача расходует заряд в4раза быстрее, BAL-070.
        public float RadioChargeSeconds=>(RadioBattery?.ChargeSeconds??0)*2;
        public int RadioRadiusMetres=>S2RadioCatalog.RadiusMetres;
        public void ConsumeRadioCharge(float seconds,bool transmitting=false)
        {
            S2Vitals.Range(seconds,0,3600);if(!RadioActive)return;var battery=RadioBattery;if(battery==null){RadioActive=false;return;}battery.ChargeSeconds=Math.Max(0,battery.ChargeSeconds-seconds*(transmitting?2:.5f));if(battery.ChargeSeconds==0)RadioActive=false;
        }
        internal void AddRadio(Guid id)
        {
            if(id==Guid.Empty||items.Any(i=>i.Id==id))throw new InvalidOperationException("Повтор UID радио");var batteryId=S1InventoryCatalog.DeterministicId(id,"radio-battery");if(items.Any(i=>i.Id==batteryId))throw new InvalidOperationException("Повтор UID батареи");Make(S1ItemTemplate.Radio,"radio",id:id);Make(S1ItemTemplate.Battery,"radio-battery",slot:S1ItemSlot.Attachment,parent:id,id:batteryId);
        }
        private void ValidateRadioMetadata()
        {
            if(RadioFrequencyKhz<S2RadioCatalog.MinFrequencyKhz||RadioFrequencyKhz>S2RadioCatalog.MaxFrequencyKhz||RadioFrequencyKhz%S2RadioCatalog.FrequencyStepKhz!=0||RadioItemId!=Guid.Empty&&!items.Any(i=>i.Id==RadioItemId&&i.Template==S1ItemTemplate.Radio)||RadioActive&&(RadioItemId==Guid.Empty||RadioChargeSeconds<=0))throw new InvalidDataException("S2_RADIO");
        }
        private void WriteRadioMetadata(BinaryWriter w){w.Write(RadioActive);w.Write(RadioFrequencyKhz);w.Write(RadioItemId.ToByteArray());}
        private void ReadRadioMetadata(BinaryReader r){RadioActive=ReadBool(r);RadioFrequencyKhz=r.ReadInt32();RadioItemId=ReadId(r);}
    }
    public static partial class S2Rules
    {
        public static ExpeditionState ProposeRadio(ExpeditionState current,bool active,int frequencyKhz)
        {
            var n=Edit(current);if(frequencyKhz<S2RadioCatalog.MinFrequencyKhz||frequencyKhz>S2RadioCatalog.MaxFrequencyKhz||frequencyKhz%10!=0)throw new InvalidOperationException("Частота30,00–80,00МГц, шаг0,01МГц");
            if(active){var radio=n.Items.Where(i=>i.Template==S1ItemTemplate.Radio&&n.Items.Any(b=>b.ParentId==i.Id&&b.Template==S1ItemTemplate.Battery&&b.ChargeSeconds>0)).OrderByDescending(i=>i.Id==n.RadioItemId).FirstOrDefault()??throw new InvalidOperationException("Нет работающего радио с батареей");n.RadioItemId=radio.Id;if(n.RadioChargeSeconds<=0)throw new InvalidOperationException("Батарея радио разряжена");}n.RadioActive=active;n.RadioFrequencyKhz=frequencyKhz;return Done(n);
        }
        public static ExpeditionState ProposeRadioPurchase(ExpeditionState current,Guid radioUid)
        {var n=Edit(current);if(n.Money<S2RadioCatalog.Price)throw new InvalidOperationException("Недостаточно денег");n.RequireAdditionAllowed();n.AddRadio(radioUid);n.RequireAdditionAllowed();n.Money-=S2RadioCatalog.Price;return Done(n);}
    }
}
