# Geopolitician

## Obecná pravidla simulace

Nové i upravované mechaniky navrhuj pro všechny státy a regiony, které splní věcné podmínky, včetně těch, které vzniknou během hry. O dostupnosti a účinku rozhodují aktuální instituce, zákony, smlouvy, zdroje, geografie a schopnosti. Totožnost země sama o sobě nestačí. Stejné pravidlo platí pro kód i datové katalogy.

Výjimku pro konkrétní zemi připusť jen v nezbytném případě, kdy společné pravidlo a věrohodné vstupy nestačí. Uveď důvod, rozsah, podmínku zániku nebo přezkoumání a test hranic výjimky. Historickou shodu ani nedostatek dat nepovažuj za důvod k výjimce.

V běžné hře nevyvolávej budoucí události podle skutečných dějin. Zachovej výchozí stav a platné závazky. Pozdější pozorování používej pro kalibraci a ověření mimo rozhodování běžící hry. Při změně ověř také jinou zemi se stejnými podmínkami a původní zemi po jejich zániku. Podrobnosti uvádějí [pravidla implementace mechanik](docs/SIMULATION-RULES.md).

## Integrace rešerší do World 2000

Při práci s novými rešeršními dávkami ověř, které už umožňují zapojit laboratorní mechaniku do hlavní hry. Jakmile jsou k dispozici obhajitelné vstupy, zapoj mechaniku do World 2000, ověř ji v běžném simulačním kroku a zapiš zdroj, použité odhady a stav integrace do [evidence rešerše](data/research/PROGRESS.tsv). Začni nejmenším použitelným historickým pilotem a postupuj po dalších doložených zemích nebo regionech.

## Zobrazení výsledků

Hráčské rozhraní a jeho API používají stav a potvrzené výsledky k datu pohledu. Projekce budoucích výsledků včetně ekonomických a daňových variant patří do interní simulace a testování podle [specifikace](docs/SPECIFICATION.md).

## Jídlo

Simulace, přeprava, obchod i pomoc používají jedinou abstraktní jednotku jídla. Údaje podle jednotlivých druhů slouží pouze jako podklad k souhrnné kalibraci podle [pořadníku rešerše](data/research/BACKLOG.md#m5-food-balances).

## Politické funkce

Ve všech hráčských zobrazeních a jejich API uváděj držitele politických funkcí a kandidáty výhradně podle politické strany. U nestraníků uváděj nezávislou příslušnost. Pravidlo platí také pro vedení stran, ministry, regiony, obce, volby, historii, události a vyhledávání, včetně starších uložených her. Nezobrazuj osobní jména ani nevytvářej náhradní jména pro budoucí období. Nové politické mechanismy musí fungovat i po skončení historických dat bez doplňování jmen.
