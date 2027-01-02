# Válečné mandáty a průběh operací

[Ovládání v kanceláři](PLAYER-DECISIONS.md#meze-války) · [Výpočet front](THEATRES.md) · [Zámořské operace](WAR-REVIEW.md)

## Co se děje během dne

1. Vláda schvaluje meze ve stejném řízení jako dříve. `WarTermination` ověřuje funkční období, platné povolení k nasazení, pravomoc pokračovat a případnou kapitulaci. Při ztrátě pravomoci končí pokyny vlády. Záznam epizody zůstává.
2. `ForcePlanning` dělí personál a dopravní kapacitu mezi války. `CampaignCommand` porovnává obranu, pokračování, jiný směr a pomoc ohroženému úseku. Nezdar, nedostatek munice a rozpad soudržnosti zkracují životnost původního plánu. Rozhodnutí zohledňuje zkušenost, kvalitu štábu a dostupná hlášení.
3. `CampaignPolicy` kontroluje otevření dalšího směru, přesměrování operace i vylodění. Do nového útoku se započítá konsolidace, dosavadní zatížení a kapacita velení. Úspěch lze využít jen jednou. Otevření nové fronty neznamená automatický přesun všech jednotek.
4. `FieldOperations` vede zvlášť připravenost, únavu, dlouhodobou zátěž, soudržnost, integraci posil a opotřebení. Vliv místního velení a nižších důstojníků vychází z personálního pokrytí. Střídání a odpočinek zmírňují zátěž. Při novém boji ve stejném regionu klesá vliv předchozích škod s časem. Fyzické opravy a odepsané kusy zůstávají v národním účtu.
5. `StaffReports` uzavírá den po výpočtu ztrát. `CampaignObservations` z nich sestaví podklad pro další rozhodnutí. Počet hlášených padlých může zaostávat. Nezávislá kontrola odstraňuje zkreslení vedením, ale zachovává prodlevu. Při míru se hlášení vyrovná s účtem. Vláda neobdrží průběžný interní počet čekající na potvrzení ani přímý přístup k nepřátelským jednotkám prostřednictvím tohoto přehledu.
6. V období po bojích navazují pravidla pro výměnu zajatců, kontrolu území, veřejné služby, demobilizaci, pozorovatele a záruky. Dohled závisí na schváleném výsledku a dostupných státech. Časově omezené nárazníkové pásmo nemění svrchovanost.

## Rozsah a návaznosti

| Oblast návrhu | Implementace a vazby |
|---|---|
| 1–10 | Společná kontrola mezí včetně náhradního směru, souběžných vylodění a letectva. Doba mezi operacemi závisí na vytížení. Při posuzování ztrát platí okamžik hlášení. |
| 11–20 | Přehodnocení hlavního směru, alternativy při nedostatku zásob, dopad neúspěšných útoků, zkušenosti a priority mezi válkami. |
| 21–35 | Fáze boje, ústup, průlom a obklíčení na sektorech, terén, opakovaný boj v poškozeném regionu, konsolidace a možnost operační pauzy. Taktický výsledek nemění sám právní hranici. |
| 36–45 | Střídání, důstojníci, nováčci, zkušenost, dlouhodobá zátěž. Stávající `ConflictRecoveryCalendar` účtuje nemocniční péči, návraty, invaliditu, zemřelé na následky zranění a dávky. Věkové dopady jsou agregované. |
| 46–60 | Evidence nasazených, převážených, uskladněných a neprovozuschopných kusů. Stávající účty dílen, použitelnosti zahraniční pomoci, výrobních lhůt a sdílení dopravy doplňuje vliv provozního opotřebení a priorit na servis. |
| 61–80 | Rozsah války, změna či omezení cíle, pokrok pro jednání, personální a ekonomické hranice, územní omezení, přístup k vojenské pomoci a zdrojům, preference posil, ochrana zkušených jednotek a nezávislá kontrola. Jmenování štábu, mimořádné výdaje a operační záloha zůstávají národními rozhodnutími. |
| 81–90 | Jednání o původních hranicích, prioritní výměna zajatců, dohled, záruky, přípustné reparace, způsob správy, tempo propouštění a vztahy po míru. Podepsaná územní dohoda má přednost před přáním jedné strany. |
| 91–100 | Dvě seřazená pravidla na válku se dvěma podmínkami, volba obě / alespoň jedna, čekání na obnovení, konec delegování, bezpečný režim při výpadku, protokol rozhodnutí. |
| 101–110 | Důvěra, stáří a rozpory místních zpráv. Zastaralá pozorování po 14 dnech odpadají. Stav armády se váží přítomnými vojáky. Rozdíl mezi potvrzením a předchozí zprávou zahrnuje i zpoždění. |
| 111–120 | Přehled v kanceláři, mapové vrstvy, historické grafy a srovnání s výchozí silou a mezemi. Nejvýše 36 třicetidenních vzorků a 32 změn rozhodnutí na účastníka. Staré uložené hry začínají sbírat historii při další uzávěrce. |

## Ověření

Po sestavení CLI v konfiguraci Release spusťte `python3 scripts/campaign-audit.py --jobs 3`. Skript používá všechny země World 2000, běžný denní krok a semena 42, 17 a 2000. Parametr `--days` umožňuje kratší kontrolu. Pouze laboratorní úvodní vyhlášení, strany a zadání cílů určují výchozí scénář. Žádné datum budoucí události, počty obětí ani výsledek nejsou vynucené.

Kontroly sledují každý den stavy personálu, techniky, zásobníků a dopravy munice, ztráty a součet úmrtí účastníků. Nenulový návratový kód signalizuje nedokončený běh nebo porušení účetní kontroly. Kontaktní den znamená alespoň jeden kontakt ve sledovaných konfliktech. Vrchol souběhu počítá bojující fronty. Doznívání konfliktu se měří i po jeho ukončení. Scénář `outward` začíná jednotlivými vyhlášeními války ze strany USA. Doplňkový `global` obrací směr vyhlášení. V případě už probíhající války zůstávají zachované původní fronty a historie. Počty obětí se mezi konflikty sčítají.

## Výsledky kontroly ve World 2000

Čísla jsou rozsahy tří běhů. Poslední sloupec udává počet běhů, v nichž po posledním kroku zůstala otevřena alespoň jedna sledovaná válka. Prvních patnáct scénářů tvoří základní sadu. Zbylé dva slouží jako srovnání.

| Scénář | Dní | Dní kontaktu | Nejvíc front | Padlí | Civilní úmrtí | Otevřeno |
|---|---:|---:|---:|---:|---:|---:|
| Itálie a Vatikán (`micro`) | 30 | 8–11 | 1 | 0 | 0 | 0/3 |
| Česko a Slovensko (`central`) | 365 | 141–176 | 1 | 2 934–3 760 | 89–115 | 0/3 |
| Rusko a Ukrajina (`ukraine`) | 730 | 131–141 | 3–4 | 15 829–22 477 | 2 611–2 653 | 0/3 |
| Indie a Pákistán, omezený cíl (`limited`) | 365 | 175–203 | 1 | 2 155–3 170 | 1 597–2 098 | 0/3 |
| Indie a Pákistán, všechna území (`general`) | 365 | 241–319 | 3–4 | 175 480–249 995 | 3 537–4 124 | 0/3 |
| KLDR a Jižní Korea (`korea`) | 365 | 249–276 | 2–3 | 15 728–16 125 | 2 531–2 728 | 1/3 |
| Čína a Tchaj-wan (`strait`) | 365 | 216–361 | 1 | 10 638–15 684 | 3 570–6 528 | 3/3 |
| Izrael a Írán (`israel`) | 365 | 217–230 | 0 | 1 030–1 164 | 1 493–1 943 | 0/3 |
| Argentina a Británie (`islands`) | 365 | 353–354 | 1 | 1 274–2 305 | 3–4 | 3/3 |
| Etiopie a Eritrea (`horn`) | 365 | 167–307 | 1 | 6 536–8 089 | 30–59 | 0/3 |
| USA a Irák (`iraq`) | 365 | 136–151 | 0 | 186–667 | 633–688 | 0/3 |
| USA a Afghánistán (`afghan`) | 365 | 101–119 | 0 | 25–30 | 23–28 | 2/3 |
| Rusko a Čína proti USA (`pacific`) | 730 | 364–436 | 3–7 | 28 287–53 959 | 16 464–18 750 | 0/3 |
| Světová válka koalic (`world`) | 730 | 400–416 | 18–19 | 170 110–185 667 | 30 838–35 620 | 0/3 |
| USA vyhlašují války ostatním (`outward`) | 730 | 234–268 | 6–15 | 20 035–26 633 | 16 004–19 248 | 2/3 |
| Indie a Pákistán, původní scénář (`border`) | 365 | 204–321 | 3–5 | 12 208–70 782 | 3 050–4 893 | 1/3 |
| Ostatní vyhlašují války USA (`global`) | 730 | 235–305 | 11–12 | 35 633–56 521 | 8 416–10 308 | 0/3 |

Ve všech 51 dokončených bězích prošly denní kontroly účtů. Dohromady zahrnují 23 085 denních kroků. Výsledky vznikaly po dávkách během vývoje. Po úpravě výběru účastníků se zopakovaly dotčené scénáře. Automatické scénáře nepoužívají hráčskou kancelář. Rozhodnutí, prodlevy, změnu vlády a limity ověřují samostatné testy.

### Jak výsledky číst

- U Indie a Pákistánu se mění počáteční cíl a rozsah mobilizace. Omezený cíl zůstal při všech semenech na jedné frontě. Počet obětí ani maximální počet front nebyl kalibračním cílem.
- Ve variantě proti USA mohlo na začátku vyhlásit válku 193 z 197 ostatních správ. Čtyři neměly vlastní pravomoc. V opačném směru se sleduje 197 dvojic. Samostatná vyhlášení nezajišťují společné velení.
- U Izraele proti Íránu a USA proti Iráku i Afghánistánu byly zaznamenané kontakty bez bojující pozemní fronty. Tyto výsledky neověřují intenzitu pozemní invaze. Výchozí stav roku 2000 nezahrnuje budoucí povolení k průchodu, vybudované nástupní prostory ani předem určený plán vylodění.
- Tři semena ověřují citlivost na výchozí podmínky a konzistenci evidence. Nestačí k odvození skutečných pravděpodobností ani k historickému potvrzení počtu obětí.
