# Hranice a státnost ve World 2000

Počátečních 198 vykazujících vlád zahrnuje i zvláštní území. Počet svrchovaných států vychází z výchozího statutu, uznaných změn, zániků a federací. Země s částečným uznáním má vlastní účetnictví. Členství v OSN sleduje samostatný seznam. Počet svrchovaných států proto nelze zaměňovat za počet členů OSN.

## Území se zvláštní správou

Vstupní [profil](../../data/catalogs/world-2000-profile.json) uvádí právní titul zvlášť od místní správy a bezpečnostního mandátu. Stávající regiony, obyvatelstvo a hospodářské účty se zachovají. Na politické mapě se přes barvu státu s právním titulem kreslí šrafování. Pokud titul není vyřešen, použije se neutrální barva. Okupace má přednost při zobrazení vojenské kontroly, sama nepřenáší svrchovanost.

| Území na počátku hry | Právní postavení | Civilní správa | Bezpečnost |
| --- | --- | --- | --- |
| Kosovo | Jugoslávie v rámci [rezoluce 1244](https://undocs.org/S/RES/1244(1999)) | UNMIK | KFOR |
| Východní Timor | Přechodná správa [podle rezoluce 1272](https://undocs.org/S/RES/1272(1999)) | UNTAET | INTERFET |
| Palestinská území | Prozatímní uspořádání | Palestinská samospráva | Sdílené místní a izraelské pravomoci |
| Západní Sahara | Sporné území | Maroko a Polisario | Rozdělená kontrola |

Jde o souhrn na úrovni modelovaných regionů. Podrobnější výchozí působnost popisuje [katalog civilní správy](../../data/catalogs/opening-civil-authority-2000.json). Rozsah samostatné obrany a diplomacie je samostatný vstup. Omezení zahrnuje zahájení války, vyslání armády do ciziny a uzavírání smluv. Místní obrana zůstává dostupná. Samotné omezené mezinárodní uznání nebo volné přidružení tato omezení nezakládá.

Při jednání se zohledňuje funkčnost institucí, bezpečnost, účast a místní podpora. Pro dohodu o sporném území musí být protistrana schopná jednat a vzájemné vztahy alespoň neutrální. Pokud existuje právní titul, po odmítnutí nezávislosti může při vstřícných vztazích vzniknout autonomie. Převzetí správy vyžaduje silnější podporu dohody a převádí regiony běžným smluvním mechanismem. Prahy a váhy jsou návrhové parametry. Při vyhlášení nezávislosti se ukončí mandát, aktualizuje vlajka a samostatně vyhodnotí zahraniční uznání.

## Historické případy

| Území | Historická reference | Jak se může výsledek odchýlit |
| --- | --- | --- |
| [Východní Timor](https://timorleste.un.org/en/about/about-the-un) | 2002, předání správy | Konflikt v území nebo nefunkční správa může předání pozdržet. Již existující účet zůstane jediným účtem. |
| [Černá Hora](https://history.state.gov/countries/montenegro) | 2003, soustátí. Od roku 2006 vystoupení | Je třeba alespoň 55 % hlasů při účasti alespoň 50 %. Přechází šest oblastí ME. Srbsko zachovává právní kontinuitu. |
| [Kosovo](https://history.state.gov/countries/kosovo) | 2008, rozhodnutí místního shromáždění | Jednostranné vyhlášení může vést k částečnému uznání. Srbský nárok a záruka třetí země mají oddělené účinky. |
| [Jižní Súdán](https://history.state.gov/countries/south-sudan) | 2005, mírový proces. Od roku 2011 rozhodnutí o oddělení | U deseti oblastí SS se sleduje místní bezpečnost, většina a účast alespoň 60 %. |
| [Bougainville](https://abg.gov.pg/peace-agreement) | [Poradní referendum](http://bougainville-referendum.org/) od roku 2019 | Mandát zůstane během šesti dalších ročních hodnocení stejný. Samostatnost vyžaduje souhlas celostátního parlamentu. |

Roky v tabulce slouží ke srovnání v kalibračních scénářích. Ve hře záleží na délce skutečného jednání. Výsledky závisejí na politických a hospodářských podmínkách a na semeni hry. Simulace má roční krok ústavního posuzování 2. února, takže nepřehrává přesné dny historických hlasování. V průběhu dohledu musí být k dispozici alespoň tři fungující vlády pozorovatelské organizace mimo konflikt. Model využívá OBSE pro Černou Horu a OSN pro území se zvláštní správou, Jižní Súdán a Bougainville. Po neúspěchu je nutné počkat a obnovit jednání. Zvláštní postup pro Bougainville nahrazuje starší losování obecného návrhu. [Implementace postupů](../../src/WorldSim.Simulation/StatusPath.cs) odděluje účast, podporu, rozhodnutí institucí a dokončení procesu.

## Jak spolu souvisejí jednotlivá pravidla

- **Místní hnutí.** Vznik ovlivňuje regionální strana, občanský konflikt nebo souběh nespokojenosti a vládní krize. Podpora reaguje na fiskální závislost, identitu, samosprávu a její omezení. Podíl jazykové a místní komunity se může překrývat. Rozlišené profily a zbytkové odhady v [modelu hnutí](../../src/WorldSim.Simulation/WorldEngine.Movements.cs) jsou herní parametry. Nejde o sčítání lidu. Ani členství v komunitě neurčuje politický názor jednotlivce.
- **Konflikt.** Povstání sleduje místní kontrolu, příjmy, zahraniční podporu a přeběhlíky. Podpora se odečítá z dostupné hotovosti dárce. Po uklidnění může následovat odzbrojení a začlenění, dohoda s odloženým hlasováním nebo dlouhodobé zmrazení. Rozpad centrální správy připouští současný vznik více států i mimo katalog. Při dobrovolném připojení je třeba sousedství a příznivý vztah k partnerovi.
- **Kontrola a právo.** Šrafování označuje podíl kontroly uvnitř stávajícího regionu. Nevytváří další geografické polygony ani nové daňové poplatníky. Rok nerušené okupace dovoluje místní správu. Po dvou letech může okupant uplatnit nárok. Vzájemná výměna vyžaduje dvě způsobilá území ze stejného míru. Výslovný zákaz postoupení zůstává účinný. Ochranná pásma omezují rozmístění vojsk. Návraty vysídlených sledují bezpečnost a obnovu správy.
- **Kontinuita.** Při úplné okupaci se hledá hostitel vlády v exilu. Po ztrátě posledního právního titulu zůstane historický záznam. Osvobození obnovuje vládu. U dokončeného postoupení lze po nejméně pěti letech v míru znovu jednat při silné místní nespokojenosti a soutěživém politickém prostředí.
- **Mezinárodní vztahy.** Každá vláda posuzuje uznání jednotlivě. Záleží na vztazích s oběma stranami a dřívějším uznání. Záruka velmoci je jednosměrná. Hra pro vstup do OSN vyžaduje dvě třetiny členů a podporu všech pěti stálých členů Rady bezpečnosti. U sporu navíc vyžaduje souhlas nárokující si vlády. Jde o konzervativní zjednodušení diplomacie. Následuje možnost členství v MMF. Omezené uznání snižuje přístup na trhy.
- **Nástupnictví.** Měna zůstává společná. Nástupci dělí obyvatelstvo včetně věkových kohort, dluh, rezervy, banky, policii, rozpočet, výzkum a část energetických účtů. Dohodnutý podíl na zdrojích upravuje rozdělení stabilizačního fondu. Dohoda se sousedem s přístavem zvyšuje váhu tohoto obchodního spojení. Nová země začíná s vlastními smlouvami. Podíly u ozbrojených sil vycházejí z obyvatelstva, umístění přístavů, domovských základen, přeběhlíků a přidělených nákupů. Jaderné síly se nekopírují. Po změně se řada produkce obnoví, index cen pokračuje.
- **Přehled.** Hráč sleduje jméno, vlajku, dosaženou fázi jednání, právní a faktickou kontrolu, nároky, hostitele, uznávající vlády, garanta a výsledky hlasování. Předem nevidí budoucí losování. Vzniklé státy mimo katalog mají regionální název a sdílený symbol.

## Regionální referendum během hry

Mimo zvláštní ústavní postupy může po třech klidných letech a při nejméně 58% podpoře vzniknout petice. Jinou cestu otevírá odzbrojení po dohodě. Předmětem je nezávislost nebo připojení ke konkrétnímu sousedovi, který zůstává stejný při dvou po sobě jdoucích ročních hodnoceních. Na straně souseda se zohledňuje i finanční tíseň. Změna sousedství ruší jednání o připojení. Přechod do cizí správy a vznik státu vstupují do účetnictví dosavadními cestami.

V únoru, květnu, srpnu a listopadu se kontroluje platnost mandátu, civilní správa a přístup voličů. Před hlasováním musí být k dispozici nezávislý dohled tří států. Pořadí upřednostňuje již vyslané pozorovatele a správní kapacitu. Okupace, boje nebo přes 15 % nedostupných voličů vedou k odkladu. Domácí a zahraniční vysídlení omezují přístup různě, přítomnost uprchlíků v hostitelském regionu sama nerozšiřuje voličskou základnu. Po přerušení je třeba půl roku klidu. Platnost mandátu činí čtyři roky.

Po souhlasu vlád následuje nejméně půl roku přípravy. Rozdíl do půl procentního bodu mezi tábory odloží potvrzení do přepočtu původních hlasů. Pro platnost se počítá 40 % účasti včetně neplatných hlasů. Rozhoduje nadpoloviční většina platných hlasů. Úspěšný výsledek vyžaduje samostatnou ratifikaci s ohledem na politické zastoupení a účinný vládní mandát každé strany. Převod se vypořádá při roční ústavní kontrole. U nového státu přispívají skutečná účast a podpora k počáteční důvěře v přechodnou vládu. Samostatná státnost nevylučuje budoucí žádost dalšího regionu.

Prahy jsou modelové parametry pro návrhy bez zvláštního právního rámce. Katalogové postupy si ponechávají vlastní kvóra a požadavky. Jednostranné vyhlášení při rozpadu správy podléhá oddělenému postupu uznávání a nemá mandát z hlasování. Roční podmíněné pokusy uvedené níže testují katalog, nikoliv četnost petic.

## Podmíněné pokusy

[Tabulka výsledků](world-territories.csv) obsahuje 5 000 semen 0 až 4 999. Pro pět zvláštních postupů předpokládá klidnou situaci, funkční instituce a neutrální odchylku stability a místní podpory. Pro katalogové návrhy vyhodnocuje stejný volební kód jako hra, přičemž ponechává ekonomiku a politické podmínky po uzávěrce ledna 2000. Sleduje únorová rozhodnutí do konce roku 2025. U Somalilandu měří zachování faktické samosprávy při autonomii 0,88 a podpoře 72 nebo vznik státu. Pásma vyjadřují zvolený herní cíl. Výsledky těchto pokusů nelze interpretovat jako empirické předpovědi ani jako frekvence z 5 000 kompletních simulací světa.

Pilot na 2 000 semenech dal Skotsku 1,65 %, Katalánsku 2,35 % a Grónsku 13,95 %. Základ podpory se změnil u Skotska ze 40 na 43 a u Katalánska z 39 na 40. U Grónska poklesla roční příležitost zahájit jednání z 2 % na 0,9 %. V závěrečné dávce se všechny sledované případy vešly do pásem. Nula úspěchů u československé nebo evropské federace nevylučuje jejich vznik při jiných politických podmínkách.

## Úplné běhy světa

| Semeno | Konec | Vládní účty | Svrchované státy | Regiony | Porušení kontrol | Velké meziroční skoky k prověření |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 2000 | 1. 1. 2026 | 200 | 194 | 3 470 | 0 | 0 |
| 42 | 1. 1. 2030 | 202 | 195 | 3 470 | 0 | 0 |

Oba běhy dosáhly předání správy Východního Timoru v roce 2002, vystoupení Černé Hory v roce 2006, jednostranného vyhlášení nezávislosti Kosova v roce 2008 a oddělení Jižního Súdánu v roce 2011. Srbsko si ponechalo členství v OSN. Kosovo na konci prvního běhu uznávalo 110 vlád, na konci druhého 101. V obou případech zůstalo mimo OSN. Parlament v obou bězích v roce 2025 odmítl ratifikovat poradní hlasování na Bougainville.

Semeno 42 navíc vedlo k samostatným účtům neuznané správy severního Kypru v roce 2005 a k dohodě o samostatnosti Abcházie v roce 2016. Tento výsledek ilustruje odchylku od skutečných dějin. Čtyři hlavní mezníky neznamenají přesnou shodu všech hranic světa.

První běh prošel také porovnáním s ekonomickou základnou `world-results-2025.csv`. U obou proběhly vnitřní účetní a populační kontroly a následná kontrola časových řad. Po doplnění samostatné podmínky dostupnosti pozorovatelů jsme oba běhy zopakovali. Soubory s výsledky auditu i četnosti v podmíněných pokusech se shodovaly s předchozí verzí. Možnost odkladu při nedostupnosti pozorovatelů ověřují [cílené testy](../../tests/WorldSim.Tests/TerritorialSettlementTests.cs).

## Reprodukce

Z kořenového adresáře repozitáře po sestavení Release spusť následující příkazy. Soubory JSON zachycují laboratorní měření a samostatné úplné běhy. Výsledný CSV porovnává roky obou běhů do 1. ledna 2026. Prázdné pole znamená, že k příslušné změně do té doby nedošlo. U Somalilandu se do tohoto pole nic nezapisuje, protože samotné roční hlášení nedokládá faktickou kontrolu.

```sh
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
dotnet "$cli" audit-territories "$world" 5000 > trials.json
dotnet "$cli" audit-all "$world" 9497 2000 --checkpoint main.gz > main.json
dotnet "$cli" audit-all "$world" 10958 42 --checkpoint long.gz > long.json
python scripts/world-territories.py trials.json main.json long.json --out results.csv
python scripts/world-validation.py --report main.json --out main --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --report long.json --out long
python scripts/test-world-territories.py
```
