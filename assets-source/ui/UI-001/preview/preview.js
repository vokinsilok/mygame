'use strict';
// Статичные примеры снимков. Код меняет только выбор/фокус/визуальный режим, не имущество.
const fixtures = [
 {id:'medkit',name:'Медицинский набор',category:'supplies',icon:'medkit',grams:460,quantity:1,condition:82,location:'В руках',description:'Полевой медицинский набор в жёстком футляре. Предмет берут в руки перед применением. Допуск и результат действия определяет игровой мир.',actions:[['use','Применить',true,''],['stow','Убрать из рук',true,''],['hands','Взять в руки',false,'Предмет уже находится в руках.']]},
 {id:'water',name:'Бутылка воды · 250 мл',category:'supplies',icon:'water',grams:280,quantity:1,condition:100,location:'Общий инвентарь',description:'Закрытая бутылка питьевой воды. В этом примере показано только содержимое карточки, без изменения жажды или объёма.',actions:[['hands','Взять в руки',true,''],['use','Применить',false,'Сначала возьмите предмет в руки.']]},
 {id:'ration',name:'Сухой паёк',category:'supplies',icon:'ration',grams:700,quantity:2,condition:96,location:'Общий инвентарь',description:'Две одинаковые упаковки в одной стопке. Масса строки включает всю стопку; объёмное содержимое и игровой эффект здесь не воспроизводятся.',actions:[['hands','Взять в руки',true,''],['use','Применить',false,'Сначала возьмите предмет в руки.']]},
 {id:'bandage',name:'Бинт',category:'supplies',icon:'bandage',grams:240,quantity:6,condition:100,location:'Общий инвентарь',description:'Стопка перевязочного материала. Выбор предмета и применение — отдельные действия. Карточка не подтверждает лечение до ответа мира.',actions:[['hands','Взять в руки',true,''],['use','Применить',false,'Сначала возьмите предмет в руки.']]},
 {id:'rifle',name:'Карабин К-1',category:'weapons',icon:'rifle',grams:3600,quantity:1,condition:64,location:'Место оружия 1',description:'Пример экземпляра оружия с текущим состоянием. Это условная иконка для композиции интерфейса, не готовая модель или подтверждённая оружейная сборка.',actions:[['hands','Взять в руки',true,''],['unequip','Снять с крепления',true,''],['use','Применить',false,'Управление оружием выполняется в игровом мире.']]},
 {id:'ammo',name:'Патроны',category:'weapons',icon:'ammo',grams:520,quantity:40,condition:100,location:'Общий инвентарь',description:'Пример одинаковых патронов одной стопки. Калибр и совместимость не задаются этим макетом; они приходят из игрового каталога.',actions:[['hands','Взять в руки',true,''],['use','Применить',false,'Доступность заряжания проверяется игрой.']]},
 {id:'jacket',name:'Полевая куртка',category:'equipment',icon:'jacket',grams:2100,quantity:1,condition:78,location:'На теле · торс',description:'Куртка полевого комплекта. Визуальные обозначения одежды в макете условны; карта экипировки не является портретом персонажа.',actions:[['unequip','Снять',true,''],['hands','Взять в руки',false,'Сначала снимите предмет.']]},
 {id:'vest',name:'Разгрузочный жилет',category:'equipment',icon:'vest',grams:1200,quantity:1,condition:86,location:'На теле · разгрузка',description:'Пример отдельного слота разгрузки. Разгрузка и бронежилет совместимы; содержимое не превращается во вложенную сумку.',actions:[['unequip','Снять',true,''],['hands','Взять в руки',false,'Сначала снимите предмет.']]},
 {id:'pack',name:'Полевой рюкзак',category:'equipment',icon:'pack',grams:900,quantity:1,condition:91,location:'На теле · рюкзак',description:'Экипированный рюкзак. Ограничение общего веса приходит готовым снимком от игры. Снятие здесь не меняет вместимость и не удаляет имущество.',actions:[['unequip','Снять',true,''],['hands','Взять в руки',false,'Сначала снимите предмет.']]},
 {id:'boots',name:'Походные ботинки',category:'equipment',icon:'boots',grams:1100,quantity:1,condition:73,location:'На теле · обувь',description:'Пара походных ботинок. Масса и состояние — явно подписанный пример данных, а не баланс реальной игровой сборки.',actions:[['unequip','Снять',true,''],['hands','Взять в руки',false,'Сначала снимите предмет.']]},
 {id:'cloth',name:'Ткань',category:'materials',icon:'cloth',grams:640,quantity:8,condition:100,location:'Общий инвентарь',description:'Материал для разрешённых рецептов. Производство и ремонт остаются отдельными игровыми действиями; этот экран их не рассчитывает.',actions:[['hands','Взять в руки',true,''],['use','Применить',false,'Используется через подходящий рецепт или ремонт.']]},
 {id:'scrap',name:'Металлические детали',category:'materials',icon:'scrap',grams:960,quantity:4,condition:100,location:'Общий инвентарь',description:'Стопка деталей одного типа и состояния. Предметы сохраняются при перевесе; макет не изменяет владение или количество.',actions:[['hands','Взять в руки',true,''],['use','Применить',false,'Используется через подходящий рецепт или ремонт.']]}
];
const slots=[['В руках','medkit'],['Место оружия 1','rifle'],['Место оружия 2',null],['Торс','jacket'],['Разгрузка','vest'],['Рюкзак','pack'],['Обувь','boots'],['Головной убор',null],['Маска',null],['Очки',null],['Перчатки',null],['Повязка',null],['Бронежилет',null],['Пояс',null],['Брюки',null],['Кобура',null],['Ножны',null],['Фляга · крепление',null],['ПНВ · крепление',null],['Футляр артефакта',null]];
const categories=[['all','Все вещи'],['equipment','Экипировка'],['weapons','Оружие'],['supplies','Припасы'],['materials','Материалы'],['other','Прочее']];
const cases={
 ready:{label:'Пример актуального снимка',banner:'',weight:12700,capacity:20000},
 loading:{label:'Пример загрузки',banner:'Получаем сведения. До загрузки предметные действия недоступны.',weight:null,capacity:null},
 pending:{label:'Пример ожидания ответа',banner:'Запрос ожидает ответа. Повторное нажатие заблокировано; вещи не изменены.',weight:12700,capacity:20000},
 stale:{label:'Пример устаревших данных',banner:'Сведения устарели. Сначала обновите их в игре; действия пока недоступны.',weight:12700,capacity:20000},
 error:{label:'Пример отказа',banner:'Не удалось выполнить действие. Имущество сохранено. Причина показана здесь; исход не подменяется успехом.',weight:12700,capacity:20000},
 full:{label:'Пример перевеса',banner:'Перевес. Предметы сохранены. Новые поступления ограничены; существующие вещи можно использовать по текущим условиям.',weight:12700,capacity:10000},
 empty:{label:'Пример пустого инвентаря',banner:'',weight:0,capacity:20000},
 denied:{label:'Пример отозванного доступа',banner:'Сведения недоступны. Проверьте соединение и доступ в игровом мире.',weight:null,capacity:null}
};
const $=id=>document.getElementById(id);
let scenario='ready',filter='all',selected='medkit',opened=true;
const icon=(name,cls='')=>`<svg class="${cls}" aria-hidden="true"><use href="#i-${name}"></use></svg>`;
const kg=grams=>new Intl.NumberFormat('ru-RU',{maximumFractionDigits:2}).format(grams/1000)+' кг';
const esc=value=>String(value).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const hasItems=()=>!['loading','empty','denied'].includes(scenario);
const available=()=>hasItems()?fixtures:[];
const visibleItems=()=>available().filter(item=>filter==='all'||item.category===filter);
const canAct=()=>scenario==='ready'||scenario==='full';
function renderFilters(){
 $('filters').innerHTML=categories.map(([id,label])=>`<button class="filter" role="tab" id="filter-${id}" data-category="${id}" data-focus="filter:${id}" aria-selected="${filter===id}" aria-controls="items-list" tabindex="${filter===id?0:-1}">${label}</button>`).join('');
}
function renderEquipment(){
 $('equipment-slots').innerHTML=slots.map(([slot,id],index)=>{
  const item=hasItems()&&id?fixtures.find(i=>i.id===id):null;
  return item?`<button class="slot ${selected===id?'active':''}" data-item="${id}" data-focus="slot:${index}" aria-label="${esc(slot+': '+item.name)}">${icon(item.icon)}<span><small>${esc(slot)}</small><strong>${esc(item.name)}</strong></span></button>`:`<div class="slot empty"><span><small>${esc(slot)}</small><strong>${hasItems()||scenario==='empty'?'Не занято':'Нет сведений'}</strong></span></div>`;
 }).join('');
}
function renderItems(){
 const items=visibleItems();
 $('item-count').textContent=hasItems()?'12 позиций':scenario==='empty'?'0 позиций':'—';
 if(scenario==='loading'){$('items-list').innerHTML=Array.from({length:5},()=>'<div class="skeleton" aria-hidden="true"></div>').join('')+'<div class="empty-list">Список ещё не загружен.</div>';return;}
 if(!items.length){$('items-list').innerHTML=`<div class="empty-list">${icon('pack')}<strong>${scenario==='denied'?'Сведения недоступны':scenario==='empty'?'Здесь пока пусто':'В этой категории нет вещей'}</strong><br>${scenario==='denied'?'Прежние предметы не показываются после отзыва доступа.':'Выберите другую категорию или пример состояния.'}</div>`;return;}
 const tabItem=items.find(i=>i.id===selected)?.id||items[0].id;
 $('items-list').innerHTML=items.map(item=>`<div class="item-row" id="item-${item.id}" role="option" aria-selected="${selected===item.id}" tabindex="${tabItem===item.id?0:-1}" data-item="${item.id}" data-focus="item:${item.id}" aria-label="${esc(item.name+', '+item.quantity+' шт., '+kg(item.grams)+', '+item.location)}">${icon(item.icon)}<span><strong class="item-title">${esc(item.name)}</strong><small class="item-location">${esc(item.location)}</small></span><span class="item-meta">${kg(item.grams)}<small>× ${item.quantity}</small></span></div>`).join('');
}
function renderCard(){
 const item=available().find(i=>i.id===selected);
 if(!item){$('selected-label').textContent='—';$('item-card').innerHTML='<div class="empty-list">Выберите предмет в списке.<br>Карточка появится после получения данных.</div>';return;}
 $('selected-label').textContent=item.location==='В руках'?'В РУКАХ':'ВЫБРАНО';
 const primary=item.actions.find(a=>a[2]);
 $('item-card').innerHTML=`<div class="hero">${icon(item.icon)}<span class="icon-caption">Условная иконка для макета</span></div><div class="item-eyebrow">${esc(categories.find(c=>c[0]===item.category)[1].toUpperCase())} / ЛИЧНЫЙ ПРЕДМЕТ</div><h3 class="item-name">${esc(item.name)}</h3><div class="condition"><span>Состояние ${item.condition}%</span><span class="condition-track"><span style="width:${item.condition}%"></span></span></div><dl class="item-facts"><div><dt>МАССА СТРОКИ</dt><dd>${kg(item.grams)}</dd></div><div><dt>КОЛИЧЕСТВО</dt><dd>${item.quantity} шт.</dd></div><div style="grid-column:1/-1"><dt>РАСПОЛОЖЕНИЕ</dt><dd>${esc(item.location)}</dd></div></dl><p class="item-description">${esc(item.description)}</p><div class="actions">${item.actions.map(a=>{const allowed=a[2]&&canAct();return `<button class="${a===primary?'action-primary':'action-secondary'}" data-action="${a[0]}" data-focus="action:${a[0]}" ${allowed?'':'disabled aria-disabled="true"'}><span>${esc(a[1])}</span>${allowed?'<span class="action-key">↗</span>':'<span aria-hidden="true">—</span>'}</button>${!allowed?`<p class="disabled-reason">${esc(canAct()?a[3]:scenario==='pending'?'Дождитесь ответа на предыдущее действие.':'Недоступно, пока сведения не актуальны.')}</p>`:''}`;}).join('')}</div><p class="card-note">Взять в руки и применить — разные намерения. Клик в этом макете не лечит, не перемещает и не расходует предмет.</p>`;
}
function render(){
 const current=cases[scenario];renderFilters();renderEquipment();renderItems();renderCard();
 $('weight').innerHTML=current.weight===null?'— <small>/ —</small>':`${kg(current.weight)} <small>/ ${kg(current.capacity)}</small>`;
 $('weight-fill').style.width=current.weight===null?'0%':Math.min(100,current.weight/current.capacity*100)+'%';
 $('weight-fill').style.background=scenario==='full'?'var(--danger)':'var(--amber)';
 $('weight-note').textContent=current.weight===null?'Вес появится вместе с разрешёнными данными.':scenario==='full'?'Перевес 2,7 кг · вещи сохраняются':scenario==='empty'?'Лимит из примерного снимка данных.':'Пример общего веса с экипировкой и предметом в руках.';
 $('state-banner').textContent=current.banner;$('state-banner').dataset.state=scenario;
 $('snapshot-label').textContent=current.label+' · не игровой ответ';
 $('hud-hands-label').textContent=scenario==='empty'?'Руки свободны':['loading','denied'].includes(scenario)?'Нет сведений':'Медицинский набор';
 $('inventory').hidden=!opened;$('closed').hidden=opened;$('close').disabled=!opened;
}
function focusKey(key){const node=Array.from(document.querySelectorAll('[data-focus]')).find(el=>el.dataset.focus===key&&!el.disabled);if(node){node.focus({preventScroll:true});node.scrollIntoView({block:'nearest'});return true;}return false;}
function pickItem(id,origin){selected=id;renderEquipment();renderItems();renderCard();focusKey(origin||'item:'+id);}
function chooseFilter(id){filter=id;renderFilters();renderItems();focusKey('filter:'+id);}
$('filters').addEventListener('click',e=>{const b=e.target.closest('[data-category]');if(b)chooseFilter(b.dataset.category);});
$('filters').addEventListener('keydown',e=>{const b=e.target.closest('[data-category]');if(!b)return;let i=categories.findIndex(c=>c[0]===b.dataset.category);const moves={ArrowRight:1,ArrowLeft:-1,ArrowDown:3,ArrowUp:-3};if(e.key in moves){e.preventDefault();i=(i+moves[e.key]+categories.length)%categories.length;chooseFilter(categories[i][0]);}else if(e.key==='Home'||e.key==='End'){e.preventDefault();chooseFilter(categories[e.key==='Home'?0:categories.length-1][0]);}});
$('items-list').addEventListener('click',e=>{const row=e.target.closest('[data-item]');if(row)pickItem(row.dataset.item);});
$('items-list').addEventListener('keydown',e=>{const row=e.target.closest('[data-item]');if(!row)return;const items=visibleItems();let i=items.findIndex(item=>item.id===row.dataset.item);if(['ArrowDown','ArrowUp','Home','End'].includes(e.key)){e.preventDefault();i=e.key==='Home'?0:e.key==='End'?items.length-1:Math.max(0,Math.min(items.length-1,i+(e.key==='ArrowDown'?1:-1)));pickItem(items[i].id);}else if(e.key==='Enter'||e.key===' '){e.preventDefault();pickItem(row.dataset.item);}});
$('equipment-slots').addEventListener('click',e=>{const b=e.target.closest('[data-item]');if(b)pickItem(b.dataset.item,b.dataset.focus);});
$('item-card').addEventListener('click',e=>{const b=e.target.closest('[data-action]');const item=available().find(i=>i.id===selected);if(!b||b.disabled||!item||!canAct())return;const a=item.actions.find(a=>a[0]===b.dataset.action&&a[2]);if(!a)return;$('intent-title').textContent='Намерение «'+a[1]+'» · '+item.name;$('intent').hidden=false;scenario='pending';$('scenario').value=scenario;render();$('dismiss-intent').focus({preventScroll:true});});
$('scenario').addEventListener('change',e=>{scenario=e.target.value;$('intent').hidden=true;render();});
$('scale').addEventListener('change',e=>document.documentElement.style.setProperty('--scale',e.target.value));
$('reset').addEventListener('click',()=>{scenario='ready';filter='all';selected='medkit';opened=true;$('scenario').value='ready';$('intent').hidden=true;render();});
$('dismiss-intent').addEventListener('click',()=>{$('intent').hidden=true;focusKey('item:'+selected)||focusKey('filter:'+filter);});
function closePreview(){opened=false;render();$('reopen').focus();}
function reopen(){opened=true;render();focusKey('item:'+selected)||focusKey('filter:'+filter);}
$('close').addEventListener('click',closePreview);$('reopen').addEventListener('click',reopen);
document.addEventListener('keydown',e=>{const editing=['INPUT','TEXTAREA','SELECT'].includes(e.target.tagName);if(e.key==='Escape'){if(!$('intent').hidden){$('intent').hidden=true;focusKey('item:'+selected);}else if(opened)closePreview();e.preventDefault();}else if(!editing&&!e.ctrlKey&&!e.metaKey&&!e.altKey&&(e.code==='KeyI'||e.key.toLowerCase()==='i')){e.preventDefault();opened?closePreview():reopen();}});
render();
