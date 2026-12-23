# Konflikty ve World 2000

Tento přehled doplňuje [zahraniční politiku](world-geopolitics.md). Všechna rozhodnutí o pohybu, účasti a změnách bojiště dělá simulace. Žádnému konfliktu není přiřazeno předem dané datum vzniku nebo vítěz.

## Od sporu k bojům

1. **Dostupnost fronty.** Po čtrnácti dnech války se u pozastavené fronty prověří jiná možnost nasazení. Rozhoduje skutečný správce cíle, pobřeží a přístup ke spojeneckému zázemí.
2. **Vylodění.** Výsadek potřebuje námořní síly, personál, kapacitu pro techniku a rozpočet. Na vhodném pobřeží lze přistát i bez zajištěného přístavu. Příjem posil tam závisí na délce držení předmostí, dodávkách a námořní převaze. Na frontu se počítá pouze oddíl, který už dorazil k určené bitvě. Odvolání přepravy spustí návrat.
3. **Změna bojiště.** Po 35 dnech bez prvního kontaktu může měsíční přezkum uzavřít nedostupnou frontu a nahradit ji jinou oblastí ze stejného sporu.
4. **Cíl operace.** Výběr upřednostňuje ohnisko incidentu nebo územního zájmu. Dále se počítá s polohou vůči iniciátorovi, pozemním spojením a přístavem. Rozšíření války nesmí znovu otevřít stejnou frontu.
5. **Boje bez pozemního střetu.** Letecká operace vyžaduje dostupné síly v dosahu, námořní střet námořnictva obou zemí. Přítomnost ve stejném námořním sektoru sama o sobě není boj. Čistě námořní střet nezatěžuje civilní obyvatelstvo na pevnině. Letecká zátěž při konkrétním cíli patří jen k tomuto regionu.
6. **Neaktivní války.** Při pravidelném přezkumu může mandát vypršet po 180 dnech bez prvního kontaktu nebo po 365 dnech klidu od posledního boje. Zůstává historie konfliktu. Nevzniká nárok na reparace ani automatické postoupení země. Platí jen pro modelované spory.

## Eskalace a účastníci

7. **Mezistátní kalibrace.** Základní měsíční pravděpodobnost otevření krize u napjatého vztahu je 0,65 %. Samotné nepřátelství musí dosáhnout alespoň 40 bodů, u opakovaného sporu 48. Aktivní incident, delší hybridní kampaň nebo závažný spor v napjatém vztahu mají vlastní podmínky.
8. **Vnitřní konflikty.** Základní měsíční šance je 0,25 % při souběhu slabosti vlády či výrazných rozdílů mezi regiony s dalšími známkami nestability. Vyhlášení vyžaduje trvalý tlak, kontroluje se bezpečnost, legitimita vlády a místní poměry.
9. **Diplomatická matice.** Příkaz `conflict-audit` kontroluje pro každou z 198 zemí přesně 197 různých partnerů, obě orientace vztahu, konečnost a meze hodnot. Z 39 006 směrů má 45 výchozí hodnotu −35 nebo nižší. Katalog `opening-relations-2000.json` má 31 doplněných párových výjimek. Zbylé vztahy používají stávající vstupy a model. Kontrola celé matice je strukturální, historické posouzení je výběrové.
10. **Historická ohniska.** V `ConflictArea.World2000` je 28 geografických ohnisek včetně oblastí možného přístupu. U dvojice zemí může jít o více oblastí. Katalog doplňuje obecné sousedství a historické vazby.
11. **Nestátní organizace.** Šest výchozích organizací má vlastní sílu, podporu, oblast, protivníka a historii incidentů. Další vznikají při povstáních. Místní podpora, financování, bezpečnost a odzbrojení mění jejich sílu.
12. **Zástupné konflikty.** Velmoc může podpořit organizaci proti svému protivníkovi. Vazba může přežít prázdnou pokladnu. Skutečná platba se přepočte kurzem dárce a odečte z hotovosti. Při incidentu lze spor rozšířit na plátce z předchozího období. Samotné podezření na podporu nestačí.
13. **Námořní hranice.** Vybrané spory o výlučnou ekonomickou zónu probíhají na moři. Poměr sil a dny střetů mění kontrolu ve sporných vodách. Výchozí rovnováha 50/50 popisuje model přístupu.
14. **Části regionů.** Sporná část má samostatnou míru kontroly. Vítězství ve sporu o část území nepřevádí správu celé provincie. Jde o podíl v existujícím regionu bez nových mapových polygonů a vlastního daňového účtu.
15. **Tranzit.** Dohoda o základně v zemi sousedící s cílem může poskytnout zázemí. Během přesunu se znovu kontroluje přístup, odvolání oprávnění a kapacita.
16. **Přeshraniční komunity.** K jazykovým a historickým vazbám přistupují sdílené náboženské menšiny. Jejich vliv vyžaduje místní vyloučení a omezená občanská práva. Používají se národní podíly z profilu roku 2000.
17. **Útoky organizací.** Incident může otevřít konzultace i mezi vzdálenými státy bez předchozího sporu. Klesající tlak se neobnovuje každý den. Tatáž událost nemůže vzniknout v místě znovu během 90 dní.
18. **Ochrana civilistů.** Humanitární krize může vyvolat politický tlak a financování akutní péče. Sledují se oběti, územní hnutí a omezení práv. Označení genocidní kampaně vyžaduje zvláštní simulované rozhodnutí o cílené perzekuci při dlouhodobé krizi a pokračujících ztrátách. Samotný počet mrtvých nestačí. Případná vojenská intervence podléhá běžnému schvalování.
19. **Voda a zdroje.** V povodích se sleduje závislost zemědělství na vodě, sklizňové ztráty a pokrytí poptávky po potravinách v hlavním populačním centru. Jde o nepřímý ukazatel, průtok řek a přehrady se samostatně nepočítají. U surovin a mořských oblastí se hodnotí nedostatek energie.
20. **Pohraniční incidenty.** Událost zvyšuje tlak, který měsíčně klesá o 16 %. Otevření incidentu samo nevyhlašuje válku. Krize vyžaduje nejméně tři měsíce a tlak alespoň 72 bodů před dalšími politickými náklady. Pravidlo přímé krize při dosažení −100 zůstává samostatné.
21. **Hospodářské odstrašení.** Výchozí obousměrný průmyslový obchod se porovnává s geometrickým průměrem výkonu obou ekonomik. Provázanost sníží pravděpodobnost krize až o 60 % a zvyšuje účinnost jednání. Jde o referenční expozici při otevření scénáře.
22. **Jaderné odstrašení.** Vzájemný jaderný potenciál násobí pravděpodobnost vzniku krize koeficientem 0,35 a dává přednost jednání. Při posuzování mandátu se dál vyhodnocuje aktuální jaderná situace.
23. **Paměť války.** Rok od uzavření konfliktu trvá ochranná lhůta. Zkušenost s délkou bojů snižuje ochotu opakovat válku, zatímco neuznané podmínky a neřešené křivdy působí opačně. Vliv zkušenosti exponenciálně slábne s časovou konstantou osm let.

## Podklady a hranice přesnosti

Výchozí geografii a časové zařazení popisují katalogy `world-2000-profile.json`, `opening-relations-2000.json`, `territorial-administrations-2000.json` a evidence [územních uspořádání](world-territories.md). Historickým rámcem jsou například [spor o Bakassi před Mezinárodním soudním dvorem](https://www.icj-cij.org/case/94), [spor o Preah Vihear](https://www.icj-cij.org/case/45), [mise OSN na Západní Sahaře](https://minurso.unmissions.org/), [mise OSN v Libanonu](https://unifil.unmissions.org/) a [mise OSN na Golanech](https://undof.unmissions.org/). Pozdější rozsudky, změny hranic a začátky skutečných válek se do hry nepředepisují.

Intenzita sporu, číselné postoje, výchozí podíly kontroly, vazby a síla organizací, vojenské dosahy a koeficienty pravděpodobnosti jsou herní odhady. Kontrola vyjadřuje i vliv místních partnerů a nepředstavuje právní uznání území. Hodnoty slouží k porovnání scénářů. Přesná pravděpodobnost konkrétní skutečné války z nich nevyplývá.

## 24. Reprodukce měření

```sh
dotnet run -c Release --project src/WorldSim.Cli -- conflict-audit data/scenarios/00-world.json 2026 2000 2001 2002
```

Příkaz kontroluje vztahy a pro každé semeno vytvoří nový svět. Denní kroky běží bez úprav mínění. Výstup ve formátu JSONL obsahuje zahájení epizod, výsledky ukončených mezistátních sporů a souhrny vždy k 1. lednu. Konflikty probíhající při otevření světa jsou vynechány, obnovení po míru se počítá samostatně. Čítač `peace` zahrnuje jak dohody, tak ukončení mandátu. `contacts` zahrnuje skutečné pozemní, letecké i námořní boje, `land` požaduje alespoň jeden aktivní den na frontě. `stalled` je stav při roční kontrole.

### Řízené kontroly

U dvanácti dvojic se na začátku v jednom směru nastavilo mínění −100 a spustil se běžný postup vyhodnocování přímé krize. Během 120 dní došlo u všech ke kontaktu. Takový test dokládá průchodnost mechanismu po vyvolání krize. Pro přirozenou četnost válek se používají samostatné běhy bez zásahu.

| Dvojice | První kontakt v roce 2000 | Pozorování |
| --- | --- | --- |
| Čína a Tchaj-wan | 27. ledna | Boje na Tchaj-wanu po přepravě |
| Izrael a Írán | 12. února | Letecké střety bez aktivních pozemních dnů |
| USA a Irák | 22. ledna | Fronta v Basře |
| USA a Írán | 28. ledna | Přesun na pobřeží a vylodění |
| Čína a Indie | 25. ledna | Východní část himálajské hranice |
| Maroko a Západní Sahara | 4. ledna | Pozemní boje ve sporné oblasti |
| USA a Afghánistán | 24. ledna | Zámořská operace |
| Čína a Filipíny | 8. ledna | Šest dní námořních střetů bez pozemní fronty |
| Argentina a Spojené království | 17. ledna | Letecká operace u Falkland |
| Ázerbájdžán a Arménie | 7. ledna | Náhorní Karabach |
| Rusko a Gruzie | 6. ledna | Abcházie |
| Izrael a Palestina | 4. ledna | Gaza |

### Přirozený vývoj

Ve třech původních kontrolních bězích do 1. ledna 2003 vzniklo celkem 17 mezistátních epizod, z nich devět mělo pozemní kontakt. Ve stejném intervalu vzniklo 17 vnitřních konfliktů. Po kalibraci a závěrečné úpravě financování vzniklo osm mezistátních epizod a ve všech došlo k pozemnímu kontaktu. Vnitřní konflikty se objevily až v delším horizontu.

| Semeno | Nové mezistátní války do 2003 | S kontaktem | Vnitřní konflikty | Incidenty |
| --- | ---: | ---: | ---: | ---: |
| 2000 | 4 | 4 | 0 | 16 |
| 2001 | 1 | 1 | 0 | 16 |
| 2002 | 3 | 3 | 0 | 17 |

Následující delší měření končí 1. ledna 2026. Proběhlo po úpravě podmínek eskalace a vypršení mandátu, před poslední úpravou zachování vazby na dárce bez rozpočtu a počáteční kontroly části sporných území. Po těchto změnách se ve stejných třech světech opakoval výše uvedený tříletý interval. Dlouhé běhy proto slouží jako kalibrační srovnání, přesné počty se při novém spuštění mohou lišit.

| Semeno | Mezistátní války | S kontaktem | Pozemní boje | Ukončené | Vnitřní konflikty | Incidenty |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 2000 | 14 | 13 | 11 | 13 | 5 | 78 |
| 2001 | 15 | 14 | 12 | 14 | 1 | 79 |
| 2002 | 15 | 14 | 12 | 15 | 4 | 89 |
| Celkem | 44 | 41 | 35 | 42 | 10 | 246 |

V žádné ze 78 ročních kontrol nebyla evidována otevřená mezistátní válka přes 190 dní bez prvního kontaktu. V šesti epizodách s kontaktem se bojovalo bez aktivní pozemní fronty. Tři běhy jsou malý vzorek, zejména pro vzácné jevy. Například samovolný začátek hybridní kampaně se v této trojici nevyskytl. Vzácné větve ověřují také řízené testy v `WorldIntegrationTests.Geopolitics.cs` a `WorldIntegrationTests.ConflictMechanics.cs`. Výsledky dokládají fungování mechanismů, jejich četnost není statisticky ověřena vůči světové databázi konfliktů.

## Kontrola velké koaliční války

Ve scénáři World 2000 se 198 zeměmi proběhlo 1 096 denních kroků od 1. ledna 2000 do 1. ledna 2003. Generátor událostí měl počáteční hodnotu 2000. Rusko vyhlásilo válku USA. V téže epizodě se na začátku přidaly Čína a KLDR k Rusku, Polsko, Jižní Korea a Japonsko k USA. Rozšířená varianta přidala na ruskou stranu Indii a Brazílii. Další členství, cíle, přesuny i mír určil běžný denní krok hry.

Krátké zkoušky s hodnotami 2000 a 42 pomohly prověřit koncentraci sil na ostrovech a správu dobytých oblastí. V prvním tříletém přepočtu vedla roční hranice pro samostatné příměří k odchodu dvanácti zemí v jednom dni. Po jejím odstranění se v původním složení ve stejný den oddělily nejvýše dvě země. Hlasování o společném míru a odchod z koalice se posuzují zvlášť.

| Ukazatel | Před úpravou | Stejné složení po úpravě | Navíc Indie a Brazílie |
| --- | ---: | ---: | ---: |
| Mírová dohoda | 28. 7. 2001 | 13. 10. 2001 | 10. 11. 2001 |
| Země zapojené do bojů | 22 | 22 | 24 |
| Dny s kontaktem | 532 | 552 | 607 |
| Maximum souběžných aktivních front | 4 | 5 | 7 |
| Samostatná příměří | 19 | 10 | 16 |
| Vojenská úmrtí | 113 154 | 90 761 | 93 401 |
| Podíl útočící strany | 84,9 % | 69,6 % | 78,4 % |
| Přímá civilní úmrtí | 15 253 | 18 819 | 24 038 |
| Nepřímá úmrtí do konce běhu | 8 285 | 11 942 | 19 056 |
| Případy vysídlení | 97 469 | 322 004 | 400 970 |
| Odchylka součtu reálného světového HDP | −2,19 % | −2,92 % | −3,12 % |

**Rozložení sil.** Při stejném složení kleslo maximum přímo bojujících na obou stranách ve Finnmarku ze 118 549 na 25 574 a na Aljašce ze 76 966 na 13 340. V Kjonggi stouplo ze 44 553 na 57 036 a otevřela se druhá korejská fronta. Spojenci sdílejí místní kapacitu, přebytek zůstává v záloze. Intenzita ztrát vychází z celkového počtu bojujících dané strany a příslušný podíl se připisuje jednotlivým armádám.

**Území.** V původním složení po úpravách Čína 11. července 2001 obsadila Severní Mariany. Po samostatném příměří 1. září skončila okupace 1. října. Místní vítězství umožnilo dočasnou správu. Trvalé postoupení by vyžadovalo územní dohodu.

**Meze měření.** Referenční svět každé verze běžel bez vynucení této války. HDP zahrnuje i další rozdíly ve vývoji světů. Vysídlení může jednu osobu zahrnout vícekrát. Každý sloupec zachycuje jediný průběh. Výsledky nepředstavují statistickou validaci. V rozšířeném běhu vyžaduje další ověření zejména proveditelnost malých transoceánských výsadků na východě USA v podmínkách roku 2000.

Regresní kontroly jsou v `tests/WorldSim.Tests/WorldIntegrationTests.WorldWar.cs`.
