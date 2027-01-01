# Národnosti a jazyky

## Obyvatelstvo a mapa

V části **Území a obyvatelstvo** jsou tři seznamy. Národnost znamená hlavní národní nebo regionální identitu. Mateřština je první jazyk. Obě rozdělení mají vlastní součet 100 % včetně zbytku „ostatní“. Další jazyky udávají podíl všech obyvatel, kteří se daný jazyk naučili jako další. Podíly u různých jazyků se mohou překrývat. U stejného jazyka se člověk započítá jen jednou.

V nabídce vrstev mapy vyber **Národnosti** nebo **Mateřské jazyky**. Odstín vyjadřuje podíl nejpočetnější pojmenované skupiny. Popisek ukáže jméno a podíl. Výběrem jediné skupiny lze sledovat její rozložení přes hranice. Přepínač úrovně mění země a regiony. Mapu sestavuje server na vyžádání pro aktuální stav nebo konkrétní uložený den.

## Výchozí stav

- [Katalog složení](../data/catalogs/communities-2000.tsv) obsahuje 200 územních profilů pro 198 vlád a 3 470 regionů světa na začátku roku 2000. Území dnešní Černé Hory a jižního Súdánu vstupují do společných účtů se svými vlastními obyvateli. Při načtení zůstává u každého regionu zachováno původní území pro sestavení výchozího profilu.
- Sloupce TSV obsahují kód území, seznam pracovních jazyků veřejné správy, podíly mateřštin a podíly identit v procentech. Podtržítko spojuje víceslovné jméno. Úřední jazyk může být i jazykem osvojeným ve škole. Pořadí určuje výchozí společný jazyk správy, právní postavení se může uvnitř země lišit.
- [Regionální katalog](../data/catalogs/communities-regions.tsv) obsahuje samostatné rozdělení mateřštin a národností pro všech 3 470 regionů. Podklady pro 133 regionů zahrnují vybrané regionální statistiky a dopočty ze sčítání. Mapy osídlení a jazykových oblastí se podařilo přiřadit alespoň k jedné skupině ve 3 306 regionech. Obě množiny se překrývají. Přesnost jednotlivých místních podílů se liší. Podrobnosti, omezení, zdroje a postup sestavení uvádí [popis podkladů](../data/research/communities/README.md).
- Geografické výpočty probíhají mimo hru. Při založení světa se regionální podíly vyrovnají podle skutečných vah populace ve scénáři. Pokud uložená hra ještě nemá profily, doplní je načtení. Již simulované místní populace se při změně katalogu zachovají.
- Hlavní podklady pro ručně sestavené a zaokrouhlené výchozí řady jsou [MySQL World, countrylanguage](https://dev.mysql.com/doc/world-setup/en/) a [ETH Zürich, Ethnic Power Relations Core 2021](https://icr.ethz.ch/data/epr/core/) v období zahrnujícím rok 2000. EPR popisuje politicky relevantní skupiny. Výběr kategorií je užší než u sčítání a nelze z něj přímo odvozovat národnost všech obyvatel. Vstupy doplňují odhady hlavní identity, lokální váhy a souhrnné jazykové skupiny. U obyvatel s více identitami model používá jednu hlavní. Neznámé podíly zůstávají oddělené.
- Regionální kontrolní body poskytují například [Statistics Canada pro Québec](https://www150.statcan.gc.ca/n1/pub/89-642-x/2010002/tbl/tbl211-eng.htm) a [ASTAT pro Jižní Tyrolsko](https://astat.provincia.bz.it/downloads/Siz_2002-eng.pdf). Jazyková příslušnost v Jižním Tyrolsku je přibližným vodítkem k mateřštině. Oba body sloužily k úpravě výchozích vah.

## Měsíční a roční krok

1. Výpočet pracuje se skutečnou přítomnou populací, doloženými přesuny a vysídlením. Běžné přesuny vycházejí ze složení zdroje před stěhováním. Příchozí v daném měsíci nemohou dál cestovat v jiném proudu. Zanedbatelné stopy menší než desetina osoby a zároveň méně než jedna desetimiliontina populace se sloučí do zbytku.
2. Vysoký zájem o přistěhování spolu s početnou diasporou může vést k přímým návratům. Trasa podléhá povolením, bezpečnosti, kapacitě odjezdů, bydlení a přijetí. Započítá se před vyrovnáním celkového migračního salda. Návrat snižuje počet krajanů v zahraničí. Při návratu vysídlených a na přímých trasách se nejdřív rezervují běžné odchody. Až 85 % vracející se skupiny může odpovídat profilu domova podle dostupných skupin v místě pobytu a dosud nerozlišeného zbytku. Je to statistická aproximace bez registru jednotlivců.
3. Znalost dalších jazyků závisí na dostupnosti vzdělání, místním zastoupení jazyka, délce pobytu a právní úpravě výuky. Každý leden se mění jen malá část nové generace podle podílu dětí, dostupnosti škol, autonomie, ochrany práv a integrace. Probíhající okupace přenos identity pozastaví. Údaje o národnosti, mateřštině, občanství, náboženství a politických preferencích se vzájemně nezaměňují.
4. Jazyková bariéra vyjadřuje omezený přístup ke správě. Znalost úředních jazyků, tlumočení, místní správa a skutečně hrazené služby ji zmírňují. Počet lidí se znalostí alespoň jednoho jazyka je přiblížen pomocí podmíněných pravděpodobností. Slabá ochrana práv a nedostupné služby mohou omezit nábor v průmyslu a službách celkem až o 4,5 procentního bodu. Pracovní síla zůstává v účetnictví zachována.
5. Změna správy přeskupí populace při zachování místních profilů. Při příští uzávěrce začne integrace pod novou autoritou. Pokojný přechod začíná s vyšší důvěrou než vojenská okupace. Přístup ke službám, práva a samospráva ovlivňují obnovu a odpor obyvatelstva.
6. Přeshraniční vazby vstupují do diplomatických sporů při konkrétní křivdě. Usazená diaspora ovlivňuje spolupráci s hostitelskou zemí, její postavení může posílit politický tlak. Národnost sama nedává hlasovací právo v další zemi. Vyloučení a dlouhodobá nespokojenost mohou vytvořit prostor pro menšinovou stranu s místním zázemím a programem občanských práv. Soutěží v běžných volbách.
7. Autonomie a federalizace zvyšují prostor pro místní služby. Nespokojenost ovlivňuje petice, existující pravidla referend a separatistická hnutí. Ozbrojená eskalace vyžaduje povstalecké síly nebo vážnou politickou krizi, vysokou podporu a další podmínky. Rozdílná mateřština sama spor nespouští.

## Kancelář vlády

V programu vlády otevři **Jazykovou politiku**. Změna ochrany menšin, podpory dvojjazyčné výuky nebo dostupnosti vícejazyčných úřadů stojí 2 body politického kapitálu. Výběr jednoho úředního jazyka nebo uznání více jazyků stojí 7 bodů a podléhá pravidlům ústavní změny. Před hlasováním vidíš navržené jazyky. Příkaz používá společnou frontu a kontrolu mandátu. Po zamítnutí se kapitál neodečte. Samotné schválení zákona ještě nezajistí obsluhu bez prostředků ve správním rozpočtu.

Vlády bez hráče každoročně vyhodnocují práva, školství a úřady podle aktuálních institucí, místní samosprávy a politické podpory menšinových stran. Změny jsou omezené a po hráčské reformě má pravidlo čtyřletou ochrannou dobu.

Postup, kontrolní hodnoty a omezení uvádí [kalibrační zpráva](calibration/communities.md).
