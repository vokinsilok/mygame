"""Создаёт статичный лист состояний UI; не подключается к игре или API."""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).parent
FONT = '/System/Library/Fonts/Supplemental/Arial.ttf'
BG = '#12191d'
PANEL = '#202b30'
TEXT = '#edf0e9'
MUTED = '#b6c3c6'
ACCENT = '#d9c58e'
image = Image.new('RGB', (1920, 1440), BG)
draw = ImageDraw.Draw(image)


def text(x, y, value, size=22, color=TEXT):
    draw.text((x, y), value, font=ImageFont.truetype(FONT, size), fill=color)


def box(x, y, w, h, fill=PANEL, outline='#4d6068'):
    draw.rectangle((x, y, x+w, y+h), fill=fill, outline=outline, width=2)


def button(x, y, label, enabled=True):
    box(x, y, 230, 48, '#344147' if enabled else '#273034')
    text(x+16, y+11, label, 20, TEXT if enabled else MUTED)


def panel(x, y, title):
    box(x, y, 900, 572, '#182126')
    text(x+24, y+18, title, 27, ACCENT)
    draw.line((x+24, y+65, x+876, y+65), fill='#4d6068', width=2)


text(40, 25, 'DEVGAME  /  UI-001-v1', 34)
text(40, 78, 'Статичный макет Unity HUD / инвентаря • нейтральное ядро • данные условные', 24, MUTED)

panel(40, 142, '01  /  В игре — компактный HUD')
text(80, 245, 'Область обзора игрока', 32, MUTED)
text(80, 295, 'Окружение здесь условно. Макет не является кадром игры.', 20, MUTED)
text(80, 390, 'Состояние', 23)
for i, (label, value) in enumerate([('Здоровье', '82 / 100'), ('Выносливость', '64 / 100'), ('Голод', 'Низкий'), ('Жажда', 'Низкая')]):
    x = 80 + i*205
    text(x, 438, label, 21, MUTED)
    text(x, 473, value, 25)
text(80, 535, '! Кровотечение — требуется бинт', 24, '#f5bd92')
text(80, 592, '1  Бинт     2  Вода     3  Фонарь', 22)
text(80, 640, 'Tab  Инвентарь                         V  Голос: обычная речь', 21, MUTED)

panel(980, 142, '02  /  Инвентарь — предмет выбран')
text(1010, 230, 'Снаряжение', 23)
for i, label in enumerate(['Куртка', 'Брюки', 'Рюкзак']):
    box(1010, 272+i*70, 225, 56)
    text(1025, 289+i*70, label, 21)
text(1260, 230, 'Рюкзак', 23)
for row in range(3):
    for col in range(4):
        box(1260+col*74, 272+row*70, 64, 60, '#263238')
box(1260, 272, 64, 60, '#4b493b', ACCENT)
text(1266, 290, 'Бинт', 18)
text(1338, 290, 'Вода', 18)
text(1590, 235, 'Бинт', 28)
text(1590, 285, 'Количество: 2', 21, MUTED)
text(1590, 325, 'Медицинский предмет', 20, MUTED)
text(1590, 365, 'Действие: применить', 20)
button(1590, 425, 'Применить')
text(1010, 525, 'Выбранный предмет: рамка + название', 22, ACCENT)
text(1010, 575, 'Запрос действия → подтверждение сервера', 21, MUTED)
text(1010, 640, 'Tab  Закрыть     Стрелки  Выбор     Enter  Действие', 21)

panel(40, 750, '03  /  Загрузка инвентаря')
text(80, 855, 'Загружаем содержимое…', 30)
text(80, 912, 'Ожидаем ответ игрового сервера.', 23, MUTED)
text(80, 955, 'Действия с предметами пока недоступны.', 23, MUTED)
for i in range(6):
    box(80+i*125, 1030, 105, 62, '#27343a')
text(80, 1130, 'Пустые ячейки — это ожидание, а не пустой рюкзак.', 22, ACCENT)
button(80, 1210, 'Закрыть')

panel(980, 750, '04  /  Связь потеряна')
text(1020, 855, '! Нет связи с игровым сервером', 29, '#f5bd92')
text(1020, 915, 'Данные могут быть устаревшими.', 23)
text(1020, 960, 'Применение и перемещение предметов недоступны.', 23, MUTED)
text(1020, 1005, 'Результат последнего действия пока неизвестен.', 23, MUTED)
text(1020, 1065, 'После подключения нужна сверка состояния.', 23, ACCENT)
button(1020, 1150, 'Переподключиться')
button(1280, 1150, 'Применить', False)
text(1020, 1240, 'Нет фиктивного успеха и автоматического повтора команды.', 21, MUTED)

text(40, 1360, 'Предложение: спокойные панели, светлый текст, тёплый акцент выбора; предупреждение обозначено также словами.', 22, MUTED)
image.save(ROOT / 'UI-001-v1-states.png')
