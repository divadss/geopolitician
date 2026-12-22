# Archiv zpracovaných podkladů

Úplné dávky před výběrem jsou v [revizi 6003814](https://github.com/divadss/geopolitician/tree/600381482aaac974fa3010e969cc6d41f4711742/data/research/inbox). Stav jednotlivých úkolů a otevřené otázky eviduje [PROGRESS.tsv](PROGRESS.tsv).

## Obchod mezi zeměmi

V [m5-bilateral-trade](inbox/m5-bilateral-trade/) zůstaly v sedmi velkých dávkách všechny řádky, které [výpočet průmyslových účtů](../../scripts/calibrate-industrial-accounts.mjs) čte pro rok 2000. Identifikátory, hodnoty, jednotky i odkazy na prameny zůstaly zachované. Původní popisy počtů položek se vztahují k úplným dávkám.

| Dávky | Původní roky | Ponechané řádky |
| --- | --- | ---: |
| BACI HS96, oba směry mezi USA a Kanadou i Čínou a Japonskem | 1999–2001 | 4 × 4 |
| Japonské celní výkazy, oba směry obchodu s Čínou | 1999–2001 | 2 × 52 |
| U.S. Census, dovoz z Kanady | 1999–2001 | 40 |

Samostatné americké dávky za roky 1999 a 2001 jsou celé v archivu. Pro rozbor jednotlivých výrobků nebo změn mezi roky použij úplné dávky. Z kořene repozitáře lze načíst například rok 1999 bez přepsání pracovních souborů.

```sh
rev=600381482aaac974fa3010e969cc6d41f4711742
git show "$rev:data/research/inbox/m5-bilateral-trade/us-census-canada-civil-hs6-imports-duties-and-monthly-totals-1999/packet.json" > /tmp/census-1999.json
```

Shodu výpočtu se [současným katalogem](../catalogs/industrial-accounts-2000.json) ověří `node scripts/calibrate-industrial-accounts.mjs --check`.

## Vojenská technika

Výchozí počty udržuj v [katalogu techniky](../catalogs/equipment-2000.tsv). [Metodika](inbox/m4-force-inventories/world-2000-equipment-scenario-defaults/packet.json) zůstává u rešerše. Soubor `scenario-counts.tsv` ve stejné složce v archivní revizi byl kopií tehdejšího katalogu.
