"""Replace the four marked preview pictures in a separate copy of the PromoDesk note."""
import argparse
import posixpath
import re
import struct
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZipFile

def insert(doc, shots, out):
    if out.exists():
        raise FileExistsError("Укажите новое имя документа. Исходная записка и существующие файлы сохраняются.")
    pictures = {}
    with ZipFile(doc) as package:
        main = "word/document.xml"
        xml = package.read(main).decode("utf8")
        rels = {r.get("Id"): posixpath.normpath(posixpath.join("word",r.get("Target")))
                for r in ET.fromstring(package.read("word/_rels/document.xml.rels"))
                if r.get("TargetMode") != "External"}
        def update(match):
            block = match.group()
            tag = re.search(r'descr="PromoDeskScreen(0[1-4])"',block)
            if not tag:
                return block
            rel = re.search(r'r:embed="([^"]+)"',block).group(1)
            image = rels[rel]
            if not image.startswith("word/media/") or not image.endswith(".png"):
                raise ValueError("Ожидался встроенный рисунок PNG.")
            png = (shots / (tag[1] + ".png")).read_bytes()
            if png[:8] != b"\x89PNG\r\n\x1a\n" or png[12:16] != b"IHDR":
                raise ValueError("Неверный формат снимка " + tag[1])
            w,h = struct.unpack(">II",png[16:24])
            if w < 1000 or h < 600 or not 1.2 <= w/h <= 1.9:
                raise ValueError("Ожидается кадр WPF из Tools/Capture.ps1")
            pictures[image] = png
            cy = int(re.search(r'<wp:extent [^>]*cy="(\d+)"',block)[1])
            cx = str(round(cy * w / h))
            return re.sub(r'(<(?:wp:extent|a:ext)\b[^>]*\bcx=")\d+',lambda m:m[1]+cx,block)
        xml = re.sub(r'<wp:inline\b.*?</wp:inline>',update,xml,flags=re.S)
        if len(pictures) != 4:
            raise ValueError("В этой версии записки не найдено четыре метки PromoDeskScreen.")
        old = "На рисунках 9–12 показаны макеты интерфейса на учебных данных. Они иллюстрируют порядок действий до запуска WPF в Windows."
        if old not in xml and "На рисунках 9–12 показаны вкладки приложения WPF" not in xml:
            raise ValueError("Проверьте версию записки и вводную строку перед рисунком 9.")
        xml = xml.replace(old,"На рисунках 9–12 показаны вкладки приложения WPF, открытые в Windows на учебной базе SQL Server LocalDB.")
        xml = xml.replace("В макете доступен экспорт в CSV. ","")
        if "макете доступен экспорт" in xml:
            raise ValueError("Обновите текст об экспорте в исходной записке.")
        ET.fromstring(xml)
        pictures[main] = xml.encode("utf8")
        with ZipFile(out,"x") as result:
            for item in package.infolist():
                data = pictures[item.filename] if item.filename in pictures else package.read(item)
                result.writestr(item,data)
    print(out.resolve())

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("document",type=Path)
    parser.add_argument("screens",type=Path,nargs="?",default=Path(__file__).resolve().parents[1]/"artifacts"/"Screenshots")
    parser.add_argument("--out",type=Path)
    args=parser.parse_args()
    insert(args.document,args.screens,args.out or args.document.with_name(args.document.stem+"_WPF.docx"))
