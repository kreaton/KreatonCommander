# Builds the demo folders shown in the video's (and the booklet's) screenshots, under a root that is mapped to P: with subst.
# Usage: python scripts/make-demo.py <root> <repository>
import os, sys, json, zipfile, datetime, random
from PIL import Image, ImageDraw

root = sys.argv[1]
repo = sys.argv[2]
random.seed(7)
T = datetime.datetime(2026, 11, 30, 9, 15).timestamp()

def w(path, text, days_ago=0, hours=0):
    p = os.path.join(root, path)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    mode = 'wb' if isinstance(text, bytes) else 'w'
    with open(p, mode, **({} if mode == 'wb' else {'encoding': 'utf-8', 'newline': '\r\n'})) as f:
        f.write(text)
    t = T - days_ago * 86400 - hours * 3600
    os.utime(p, (t, t))

def d(path):
    os.makedirs(os.path.join(root, path), exist_ok=True)

def photo(path, seed, days_ago):
    rnd = random.Random(seed)
    img = Image.new('RGB', (1600, 1067))
    dr = ImageDraw.Draw(img)
    top = (rnd.randint(60, 140), rnd.randint(110, 190), rnd.randint(190, 250))
    bot = (rnd.randint(200, 250), rnd.randint(150, 210), rnd.randint(90, 150))
    for y in range(1067):
        f = y / 1066
        dr.line([(0, y), (1600, y)], fill=tuple(int(top[i] * (1 - f) + bot[i] * f) for i in range(3)))
    for _ in range(3):
        x = rnd.randint(0, 1600)
        dr.polygon([(x - 700, 1067), (x, rnd.randint(420, 700)), (x + 700, 1067)],
                   fill=(rnd.randint(30, 80), rnd.randint(70, 120), rnd.randint(50, 90)))
    dr.ellipse([1150, 150, 1330, 330], fill=(255, 236, 170))
    p = os.path.join(root, path)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    img.save(p, quality=88)
    t = T - days_ago * 86400
    os.utime(p, (t, t))

P = 'Projects'
for sub in ['Archive', 'Events', 'Invoices', 'Music', 'Photos 2026', 'Reports', 'Website/images', 'Website/scripts']:
    d(f'{P}/{sub}')

w(f'{P}/Budget 2026.csv', 'Month;Income;Costs\nJanuary;4200;3100\nFebruary;4350;2900\nMarch;4100;3300\n', 3)
with open(os.path.join(repo, 'KreatonCommander', 'Assets', 'KreatonCommander-256.png'), 'rb') as f:
    w(f'{P}/logo.png', f.read(), 1, 23)
w(f'{P}/notes.txt', 'Call the printer about the flyers.\nBook the venue for the spring meeting.\nSend the budget to Anna before Friday.\n', 0, 2)
w(f'{P}/README.md', '''# Projects

Everything for this year's projects lives here.

## Folders

| Folder | What's in it |
| --- | --- |
| Invoices | Paid and unpaid invoices, one PDF each |
| Photos 2026 | Pictures from the trips and the events |
| Reports | Quarterly reports |
| Website | The club's web site |

## To do

- Finish the **Q4 report** before Christmas
- Move last year's photos to the *archive* disk
- Check that the web site backup is up to date

> Tip: press F3 on any file to look at it.
''', 0)
# More everyday files, so the taller window of the video has a full list.
for name, size, days in [('Annual meeting.pptx', 412000, 9), ('Contacts.vcf', 5200, 33), ('Flyer spring.pdf', 268000, 14),
                         ('Members 2025.xlsx', 48000, 330), ('Minutes 2026-10.docx', 31000, 41), ('Minutes 2026-11.docx', 29500, 6),
                         ('Packing list.txt', 900, 70), ('Club logo.svg', 7400, 120), ('Volunteers.xlsx', 22000, 4)]:
    w(f'{P}/{name}', bytes(random.randrange(256) for _ in range(size)), days, 5)
for name, days in [('2024 accounts.pdf', 700), ('2025 accounts.pdf', 330)]:
    w(f'{P}/Archive/{name}', b'%PDF-1.4\n% demo\n' + bytes(random.randrange(256) for _ in range(40000)), days)
for name, days in [('Christmas party.docx', 3), ('Spring fair.docx', 90)]:
    w(f'{P}/Events/{name}', bytes(random.randrange(256) for _ in range(26000)), days)

for i, (name, days) in enumerate([('2026-09 Printing', 80), ('2026-10 Venue hire', 45), ('2026-11 Web hosting', 12)]):
    w(f'{P}/Invoices/{name}.pdf', b'%PDF-1.4\n% demo\n' + bytes(random.randrange(256) for _ in range(30000 + i * 7000)), days)
for name, days in [('Q1 report.docx', 240), ('Q2 report.docx', 150), ('Q3 report.docx', 60), ('Members.xlsx', 20)]:
    w(f'{P}/Reports/{name}', bytes(random.randrange(256) for _ in range(random.randint(18000, 90000))), days)
for name in ['Morning.mp3', 'Rainy day.mp3', 'Sunset drive.mp3']:
    w(f'{P}/Music/{name}', bytes(random.randrange(256) for _ in range(random.randint(300000, 600000))), 200)
for i, name in enumerate(['Beach', 'Forest walk', 'Harbour', 'Mountain view', 'Summer party', 'Sunset']):
    photo(f'{P}/Photos 2026/{name}.jpg', i, 30 + i * 25)

html = '''<!DOCTYPE html>
<html>
<head>
  <title>Our club</title>
  <link rel="stylesheet" href="style.css">
</head>
<body>
  <h1>Welcome to our club</h1>
  <p>We meet every Tuesday at 7 pm.</p>
  <p>New members are always welcome.</p>
  <script src="scripts/menu.js"></script>
</body>
</html>
'''
w(f'{P}/Website/index.html', html, 2)
w(f'{P}/Website/robots.txt', 'User-agent: *\nAllow: /\n', 40)
w(f'{P}/Website/style.css', 'body { font-family: sans-serif; margin: 2em; }\nh1 { color: #1e2a78; }\n', 2)
w(f'{P}/Website/scripts/menu.js', 'document.title = "Our club";\n', 40)
photo(f'{P}/Website/images/header.jpg', 20, 40)

# Website backup.zip: the site as it was a while ago
zp = os.path.join(root, P, 'Website backup.zip')
with zipfile.ZipFile(zp, 'w', zipfile.ZIP_DEFLATED) as z:
    for dp, _, files in os.walk(os.path.join(root, P, 'Website')):
        for fn in files:
            full = os.path.join(dp, fn)
            z.write(full, os.path.relpath(full, os.path.join(root, P)))
t = T - 20 * 86400
os.utime(zp, (t, t))

# Backup: an older copy of the web site, for Compare and Synchronize
B = 'Backup/Website'
w(f'{B}/index.html', html.replace('every Tuesday at 7 pm', 'every Monday at 8 pm').replace(
    '  <p>New members are always welcome.</p>\n', ''), 60)
w(f'{B}/robots.txt', 'User-agent: *\nAllow: /\n', 40)
w(f'{B}/style.css', 'body { font-family: serif; }\n', 60)
w(f'{B}/old-banner.png', bytes(random.randrange(256) for _ in range(24000)), 300)
d(f'{B}/scripts')
d(f'{B}/images')

for dp, dirs, _ in os.walk(root):
    for dd in dirs:
        os.utime(os.path.join(dp, dd), (T, T))
print('demo ready')
