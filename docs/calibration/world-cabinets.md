# Parlamentní vlády ve World 2000

Kalibrační srovnání vychází z [ParlGov](https://www.parlgov.org/data-info/), Holger Döring, Alexandra Quaas, Maike Hesse a Philip Manow, vývojové vydání z 4. 11. 2023. [Tabulka pozorování](cabinet-benchmark.csv) obsahuje jen kódy zemí, data voleb a jmenování, počty stran a mandátů a příznak dočasné vlády. Hra ji nenačítá.

## Srovnatelnost

Země musí mít ve výchozím roce 2000 výkonnou moc závislou na důvěře parlamentu a zároveň záznamy o parlamentních volbách v ParlGov. Výběr je pevný i při pozdější změně režimu. Jsou v něm zastoupeny především evropské demokracie. Pro ostatní kontinenty, autoritářské režimy a dobu po roce 2022 nelze z výsledků automaticky odvozovat správnou četnost změn vlád.

- V letech 2000 až 2022 proběhlo ve 35 zemích 228 parlamentních voleb. Z 193 intervalů mezi dvěma volbami v téže zemi bylo 34 kratších než 913 dní. Jde o kontrolu rozdělení délek mandátů. Samotná délka neurčuje právní důvod voleb.
- K volbám se přiřazuje první řádná vláda podle mandátu příslušného parlamentu. Chybějící vláda neznamená nulové čekání. Stejné pravidlo platí na konci roku. Vzorek obsahuje 218 takových dvojic. Medián činí 31 dní a 90. percentil 76,6 dne.
- Z 368 řádných vlád bylo 292 vícestranických a 111 bez vlastní nadpoloviční většiny mandátů. Strana, která vládu jen podporuje při hlasování o důvěře, se nepočítá mezi členy vlády. Obě skupiny se mohou překrývat. Změnu bez voleb představuje dalších 150 řádných vlád jmenovaných za stejného parlamentu. Dočasných vlád bylo 50.
- Délka se měří od začátku jedné řádné vlády do začátku další řádné či úřednické vlády. Vlády před prvními pozorovanými volbami a období bez známého následníka se do mediánu nezahrnují. Medián 334 dokončených intervalů je 609 dní. Při dlouhém přerušení ústavního pořádku může tato míra dobu skutečného výkonu úřadu nadhodnotit.
- Skutečné vlády v ParlGov se mohou změnit například po demisi premiéra. Hra sleduje jmenování kabinetu, přímou volbu premiéra a změnu složení vládních stran. Výměna ministra uvnitř jedné strany sama o sobě novou vládou není. Volební jednání, která skončí zrušením prozatímního výsledku, nepřidají druhé volby. Události ve stejný den se pro jeden kabinet započtou jen jednou.

## Vláda v demisi a jednání o podpoře

Dosavadní vláda v demisi si ponechává příslušnost ministrů ke stranám a nemá pravomoc běžně schvalovat reformy nebo vysílat novou vojenskou výpravu. Jmenovaná úřednická vláda má samostatný mandát. Když parlamentní zvyklosti nevyžadují nové hlasování a stejné vládní strany se znovu dohodnou na stejném předsednictví, mohou ve funkci pokračovat. Při konstruktivním vyjádření nedůvěry nastává výměna až při volbě nástupce.

Podle [metodiky ParlGov](https://parlgov.org/data/codebook.pdf#page=4) se pouhé pokračování vlády po volbách nebo rozpuštění parlamentu započítá teprve při trvání delším než tři kalendářní měsíce. Skutečné jmenování úřednické vlády a ztráta důvěry s přechodem do demise se počítají samostatně i při kratším trvání. Kalibrační skript vyhodnotí uplynulou dobu až po načtení všech roků daného běhu. Tři měsíce nejsou pravidlem hry. Vláda může skončit i druhý den.

Při sestavení vlády rozhodují volební výsledky, rozdíly v programu, vzájemná důvěra, předchozí spolupráce a ústavní podmínky. Pro délku konzultací je důležitý efektivní počet parlamentních stran, tedy převrácená hodnota součtu čtverců jejich podílů na křeslech, a těsný souboj o vedení. Při jednání o rozpočtu může část opozice tolerovat jednotlivý návrh bez účasti ve vládě. Vzory představují [negativní parlamentarismus v Dánsku](https://www.ft.dk/-/media/sites/ft/pdf/publikationer/folketinget_the-danish-parliament-at-christiansborg_oktober_2025.pdf#page=5) a [dohody o podpoře na Novém Zélandu](https://gg.govt.nz/publications/institute-policy-studies-seminar). Národní zvyklosti a výjimky pro jednotlivé druhy rozpočtových zákonů zastupuje obecné pravidlo o typu hlasování.

## Zkrácení mandátu sněmovny

Kabinet může zvažovat předčasné volby při růstu podpory. Návrh kabinetu a rozhodnutí hlavy státu mají odlišné podmínky. Vycházejí například z [irské ústavy, čl. 13.2](https://www.irishstatutebook.ie/eli/cons/en/html) a [britské praxe před rokem 2011](https://publications.parliament.uk/pa/cm201011/cmbills/064/en/2011064en.pdf#page=2). Ve Španělsku je podle [čl. 115](https://www.boe.es/buscar/act.php?id=BOE-A-1978-31229&p=20260520&tn=0) obvyklý nejkratší odstup rok a podle [čl. 42 volebního zákona](https://www.boe.es/buscar/act.php?id=BOE-A-1985-11672&p=20240802&tn=1) následují volby 54. den. Na Islandu se používá nejzazší [ústavní lhůta 45 dnů](https://www.government.is/library/01-Ministries/Prime-Ministrers-Office/constitution_of_iceland.pdf#page=4). Žádná pozdější historická změna se těmito údaji automaticky nespouští.

Sněmovna může mít ještě vlastní cestu. Hra při hlasování rozlišuje tyto případy.

| Výchozí pravidlo | Požadavek na zkrácení mandátu |
| --- | --- |
| [Rakousko, čl. 29 odst. 2](https://ris.bka.gv.at/NormDokument.wxe?Abfrage=Bundesnormen&Anlage=&Artikel=29&FassungVom=1998-01-30&Gesetzesnummer=10000138&Paragraf=&Uebergangsrecht=) a [čl. 31](https://www.ris.bka.gv.at/NormDokument.wxe?Abfrage=Bundesnormen&Artikel=31&Gesetzesnummer=10000138) | Většina odevzdaných hlasů za účasti alespoň třetiny poslanců |
| [Maďarsko, čl. 24 a 28](https://static.valasztas.hu/ujweb/alk_en.htm) | Většina přítomných za účasti nadpoloviční většiny poslanců |
| [Chorvatsko, čl. 78](https://www.servat.unibe.ch/icl/hr01000_.html) a [Izrael, § 34](https://main.knesset.gov.il/EN/activity/Documents/BasicLawsPDF/BasicLawTheKnesset.pdf#page=12) | Více než polovina všech mandátů |
| [Litva, čl. 58](https://www.lrs.lt/home/Konstitucija/Constitution.htm) | Alespoň tři pětiny všech mandátů |
| [Polsko, čl. 98 odst. 3](https://www.sejm.gov.pl/prawo/konst/angielski/konse.htm) | Alespoň dvě třetiny všech mandátů |

Při politické krizi se mohou poslanci na zkrácení mandátu dohodnout i bez nedůvěry vládě. Zisk proti minulému výsledku, soudržnost, riziko nezvolení a postavení ve vládě ovlivňují podporu klubů. Účast, ochota hlasovat, podpora pětiny obsazených míst pro zařazení návrhu a tříměsíční prodleva před dalším pokusem jsou modelová zjednodušení. Dohoda o toleranci kabinetu nepřidává hlasy pro zkrácení mandátu. Po schválení zůstane do voleb omezená správa. Ve zrušeném či prozatímním parlamentu se takové hlasování nekoná.

## Neúspěšné sestavování vlády

Jednání se obnoví k určenému dni. Kontrolují se platné mandáty, přípustnost stran, složení kabinetu i vnější podpora. Po úspěchu se před jmenováním podporovatelé ověří ještě jednou. Odmítnutí, další pověření, rozpuštění parlamentu a nástup úřednického kabinetu se zapisují samostatně. Rozjednané pokusy, datum prvního zamítnutí a pořadí už pověřených klubů přežijí uložení hry.

| Vzor ústavního postupu | Podmínky použití |
| --- | --- |
| [Bulharsko, čl. 99](https://www.parliament.bg/en/const%20) | Po nezdaru nejsilnějšího klubu následuje druhý, pak další klub. Při vyčerpání možností přichází úřednická vláda. Prezident nesmí poslední tři měsíce mandátu rozpustit sněmovnu. I tehdy jmenuje přechodný kabinet, který může počkat na konec zákazu rozpuštění. |
| [Řecko, čl. 37](https://www.hellenicparliament.gr/UserFiles/f3c70a23-7696-49db-9148-f24dce6a27c8/THE%20CONSTITUTION%20OF%20GREECE.pdf#page=58) a [čl. 41](https://www.hellenicparliament.gr/UserFiles/f3c70a23-7696-49db-9148-f24dce6a27c8/THE%20CONSTITUTION%20OF%20GREECE.pdf#page=61) | Tři pověření po třech dnech. Po neúspěchu následuje přechodný kabinet a volby do 30 dnů. |
| [Rumunsko, čl. 89](https://www.cdep.ro/ords/pls/dic/site.page?id=256&idl=2&par1=3) a [předložení vlády](https://www.cdep.ro/ords/pls/dic/site.page?id=371&idl=2&par1=3) | Prezident může jednat po dvou zamítnutích a 60 dnech od první žádosti, jen jednou ročně a mimo poslední půlrok svého období. |
| [Litva, čl. 58](https://e-seimas.lrs.lt/portal/legalActPrint/lt?category=TAD&documentId=TAIS.211295&jfwid=rivwzvpvg) | Dvě zamítnutí programu v 60 dnech a ochrana posledních šesti měsíců mandátu prezidenta. Vedle toho lze jednat po přímé ztrátě důvěry nebo hlasovat o zkrácení mandátu. |
| [Španělsko, čl. 99 odst. 5](https://constitucion.congreso.es/constitucion-1978/texto-de-la-constitucion?categoryID=243631&delta=40) a [čl. 115](https://www.boe.es/buscar/act.php?id=BOE-A-1978-31229&p=20260520&tn=0) | Dva kalendářní měsíce od první neúspěšné investitury. Výslovná výjimka z běžného ročního odstupu. |
| [Švédsko, pravidla jmenování](https://www.riksdagen.se/globalassets/03.-dokument-och-lagar/bestall-och-ladda-ner/other-languages/grundlagar-2023-engelsk-web.pdf#page=80) a [mimořádných voleb](https://www.riksdagen.se/en/how-the-riksdag-works/democracy/elections-to-the-riksdag/) | Čtyři odmítnuté návrhy. Pokud další řádné volby připadají na následující tři měsíce, čeká se na ně. Mimořádné volby vyplní jen zbytek období. |

Další omezení rozpuštění pokrývají [návrh premiéra ve Finsku](https://www.presidentti.fi/en/presidency/duties/) podle [§ 26](https://www.finlex.fi/api/media/statute-foreign-language-translation/688686/mainPdf/main.pdf#page=6), [souběh závěrů volebních období v Itálii](https://www.senato.it/sites/default/files/media-documents/Costituzione_INGLESE.pdf#page=44), [prvních a posledních šest měsíců v Portugalsku](https://www.parlamento.pt/Legislacao/Documents/Constitution7thRev2010EN.pdf#page=69) a [lhůtu 20 až 40 dní a zákaz opakování do jednoho roku ve Francii](https://qpc360.conseil-constitutionnel.fr/constitution-4-octobre-1958). Ochranná lhůta po předčasné volbě běží od hlasování. Nová řádná volba ji nespouští znovu. Kde záleží na kalendářním roce rozhodnutí, uchovává se také den rozpuštění.

Čas na porady a skutečný okamžik předložení návrhu jsou zjednodušené. Ve Švédsku se počítá se čtrnácti dny mezi návrhy a s otevřením sněmovny v den voleb. Ve Španělsku je první neúspěšná investitura po 21 dnech, v Rumunsku se žádost posuzuje po deseti dnech. V Litvě je projednání po 30 dnech, samostatné nevyslovení žádného rozhodnutí se nesleduje. V Bulharsku se modelují týdenní kola a ze zbývajících skupin třetí pověření dostane nejsilnější přípustná. Společné porady v Řecku shrnuje závěrečná kontrola většiny. U francouzských předčasných voleb používáme 35 dní. V případech s určeným předsedou lze jednat o složení vlády souběžně. I tehdy může vzniknout neshoda nebo může uplynout [lhůta přímo zvoleného premiéra](https://www.gov.il/en/pages/elections-in-israel-1996-background).

## Opoziční smlouvy a podpora při hlasování

Složení kabinetu, závazek kladně hlasovat o důvěře a rozpočtu a závazek nehlasovat pro pád vlády mají rozdílné důsledky. Tolerující strana zůstává v opozici. Na jednotlivých zákonech a rozpočtu musí kabinet teprve získat podporu. Dohoda sama nezajistí souhlas s vojenskou výpravou ani s dodatečnými výdaji na obranu. Hlasování o přítomných rozlišuje člena, který se zdržel, od člena, který opustil sál.

- V Česku má na začátku vládní strana 74 z 200 poslanců. Druhá strana se 63 mandáty se podle [smlouvy z 9. července 1998](https://vlada.gov.cz/assets/clenove-vlady/historie-minulych-vlad/prehled-vlad-cr/1993-2010-cr/milos-zeman/Opozicni-smlouva.pdf#page=1) zavázala nevyvolávat ani nepodpořit vyslovení nedůvěry. Pro hlasování o rozpočtu se žádný budoucí dodatek nepředpokládá.
- Na Novém Zélandu je ve vládě 59 ze 120 poslanců. Sedm poslanců s dohodou o důvěře a rozpočtu tvoří v těchto hlasováních součást většiny. Jejich strana zůstává mimo kabinet.
- V libovolném dalším parlamentu může při jednání vzniknout dlouhodobější dohoda o toleranci mezi stranami, které spolu dokážou jednat a mají historii spolupráce. Jedno zdržení při volbě premiéra k tomu nestačí. Při ztrátě důvěry nebo zákazu strany může dohoda skončit. Při vstupu do vlády odpadá závazek opoziční strany. Po volbách se podpora vyjednává znovu.

## Soutěž o mandáty

[Výběr z ParlGov](../../data/research/parlgov-challengers-2000.csv) doplňuje 34 kandidujících stran v 17 zemích. V posledních parlamentních volbách před začátkem simulace dostaly hlasy, ale nezískaly mandát. Hlasování má vlastní identifikátor i datum. U vícedenních voleb se evidované datum může lišit od dne otevření volebních místností. Seznam je omezený na identifikovatelné organizace. Nezachycený zbytek hlasů se rozděluje poměrně mezi původní poslanecké strany. Podíl nově doplněné strany je vstupem pro první průzkum. Její dlouhodobá životaschopnost se odvíjí od podpory, členstva a ochoty ostatních stran ke spolupráci.

V Austrálii kandidují členové koalice samostatně. Ve volbách 1998 získali podle [Australské volební komise](https://www.aec.gov.au/About_AEC/Publications/electoral_pocketbook/archived/2013-electoral-pocketbook.pdf#page=88) liberálové 64 a národní strana 16 křesel ze 148. [Rozdělení mandátů](https://www.aec.gov.au/about_aec/Publications/electoral_pocketbook/archived/2013-electoral-pocketbook.pdf#page=90) určuje hrubou regionální sílu národní strany. Programové rozdíly obou partnerů jsou odvozené z původního společného profilu. V Kanadě vychází soustředění podpory Québeckého bloku z [volebních výsledků roku 1997](https://elections.ca/content.aspx?dir=rep%2Foff%2Fdec3097&document=res_table08&lang=e&section=res). Váhy regionálních základen a politických os jsou aproximací. Simulace nepřebírá výsledky budoucích voleb ani načasování fúzí.

Lokální úpravy vstupů a stran uchovává [evidence změn](../../data/research/party-adjustments-2000.json). Při aktualizaci nejprve spusťte `node scripts/opening-assemblies.mjs`, potom `python3 scripts/political-baselines.py`. Při importu PPEG provede první krok přímo `prepare-assemblies.mjs`. Před výměnou výchozího parlamentu je nutné ověřit použitelnost jeho volební mapy, pozdější sestavy klubů a dalších studií.

## Preferenční hlasy a druhá kola

Ve francouzských obvodech potřebuje kandidát v prvním kole [nadpoloviční většinu hlasů a čtvrtinu registrovaných voličů](https://www.legifrance.gouv.fr/codes/section_lc/LEGITEXT000006070239/LEGISCTA000006134754/1999-03-26/). Do dalšího kola postupují [kandidáti s podporou alespoň 12,5 % registrovaných](https://www.legifrance.gouv.fr/codes/article_lc/LEGIARTI000006353379/2000-06-07), případně se výběr doplní na dva nejlepší. Mohou tak zůstat i tři soupeři. Pro Írán platí [hranice čtvrtiny hlasů](https://wwwex.ilo.org/dyn/natlex2/natlex2/files/download/91816/IRN91816%20Eng.pdf#page=2). Podmínky jsou součástí volebního předpisu. Změna metody nebo přijetí nové ústavy je může nahradit.

Při [alternativním hlasování](https://aec.gov.au/Elections/Federal_Elections/1998/report/voting.htm) vypadává postupně poslední kandidát. Hlasující přecházejí k dosud přítomným stranám podle programové blízkosti, vzájemné přijatelnosti a síly kandidátů. Vliv společné nominace nebo doporučení stran se odděluje od samotného hlasování. Celostátní podíl vychází z prvních preferencí. Obě kola parlamentních voleb se počítají ve stejném termínu. Část voličů vyřazených stran se druhého kola neúčastní. Ve vícečlenných většinových obvodech Íránu a Mali se jednotlivé mandáty zatím modelují odděleně.

U [přenosného hlasu](https://www.electoralcommission.ie/irelands-voting-system/) určuje Droopova kvóta počet mandátů. Po jejím dosažení využije přebytek nejprve další kandidát stejné strany. Po vyřazení celé listiny se hlasy přenášejí mimo ni. Model pracuje se skupinami kandidátů a přibližnou velikostí volebních obvodů uvnitř regionu. Pro Irsko vychází z [rozdělení 166 křesel mezi 41 obvodů](https://data.oireachtas.ie/ie/oireachtas/libraryResearch/2023/2023-11-21_bill-digest-electoral-amendment-bill-2023_en.pdf#page=10), pro Maltu z [pěti mandátů na obvod](https://electoral.gov.mt/ElectoralDivisions). [Maltská ústavní novela z roku 1996](https://legislation.mt/eli/act/1996/11/eng/pdf#page=2) umožňuje při splnění podmínek většinovou opravu. Dočasně přidaná křesla se po volbách evidují zvlášť. Při dalším hlasování se opět začíná standardním počtem mandátů.

## Regionální strany a volební obvody

Pro [Británii](https://researchbriefings.files.parliament.uk/documents/RP01-37/RP01-37.pdf#page=20) a [Severní Irsko](https://www.ark.ac.uk/elections/fw97.htm) se do první simulované kampaně promítají výsledky z roku 1997. Aliance Severního Irska měla v této části země 8 % a celostátně přibližně 0,2 %. Může tak pokračovat i bez křesla v Dolní sněmovně. Podporu stran soustředěných ve Skotsku, Walesu a Severním Irsku vážeme na regiony rozlišované ve hře. Doplňujeme i kandidaturu Strany nezávislosti Spojeného království a podíl UK Unionist Party.

Další geografické vazby vycházejí z [belgických voleb 1999](https://verkiezingsresultaten.belgium.be/nl/election-results/kamer-van-volksvertegenwoordigers/1999/rijk/155423), [španělských voleb 1996](https://infoelectoral.interior.gob.es/es/elecciones-celebradas/area-de-descargas/), [švýcarských souhrnů za kantony](https://dam-api.bfs.admin.ch/hub/api/dam/assets/340170/master#page=75) a z italského zastoupení [Jižního Tyrolska](https://legislature.camera.it/deputati/composizione/leg13/elezioni/01.sistema/circoscrizioni_rp0613.asp) a [údolí Aosty](https://www.regione.vda.it/Amministrazione/Elezioni/Dati_e_risultati/default_i.asp). V Bruselu mohou získávat hlasy obě jazykové skupiny. Hranice jazyků a správních regionů se vždy nekryjí. Koeficienty zachycují odhad relativní síly v regionech rozlišovaných simulací.

Před prvním průzkumem se matice regionů a stran jednorázově vyrovná postupným přepočítáváním řádků a sloupců. Řádky sečtené za všechny strany mají 100 %. Sloupce vážené populací se přibližují celostátnímu výsledku. Po zahájení hry už podporu mění volební účast, vláda, program, kampaň a místní podmínky. Stranu se silnou místní základnou může dlouhé zadlužení ohrozit, krátkodobě nízký celostátní podíl sám o sobě její zánik nezpůsobí.

Ve Španělsku vychází složení obvodů z [dekretu pro volby 1996](https://www.boe.es/buscar/doc.php?id=BOE-A-1996-508&lang=es). Při nových volbách platí [články 161 až 163 volebního zákona](https://www.boe.es/buscar/act.php?id=BOE-A-1985-11672&p=19940331&tn=1#a162). Padesát provincií má po dvou zaručených mandátech. Ceuta a Melilla mají každá jeden. Zbývajících 248 křesel se přiděluje podle velikosti provincií metodou největších zbytků. Podíl oprávněných voličů slouží jako zástupná hodnota podílu obyvatel, protože model používá v jedné zemi stejnou věkovou hranici a věkovou strukturu. Tříprocentní hranice, taktické hlasování i případný přínos společné kandidátky se posuzují po obvodech. Prázdné lístky se nesledují odděleně. Změna volební soustavy, velikosti sněmovny nebo složení území může původní mapu vyřadit.

## Voliči bez pevné stranické vazby

Místní průzkum odděluje dlouhodobé příznivce od voličů, kteří zvažují širší okruh stran. Váha druhé skupiny roste s podílem mladých dospělých, nerozhodnutých voličů a nižší loajalitou. Závisí i na možnosti skutečně vybírat. Při soutěži méně než tří připuštěných stran se rozšíření výběru neuplatní. U většinového systému s jedním kolem je slabší kvůli strategickému hlasování.

Pro tuto část voličů se dosah strany mění s odmocninou velikosti základny a s místní přítomností. Úhrnná váha zúčastněných stran v regionu zůstává stejná. Vliv programu, organizační sítě, výsledků vlády a probíhající kampaně se posuzuje až nad těmito váhami. Krátký vzestup během kampaně v otevřené soutěži se do trvalého jádra strany přímo nepřenáší. Rychlost změn a váhy jsou parametry modelu.

[Místní a regionální volby](local-elections.md) mají samostatný kalendář. Obecní a regionální hlasování se do statistiky celostátních voleb nezapočítává.

## Prezidentská volba navázaná na sněmovnu

U obou způsobů se nejprve uzavírá volba zákonodárného sboru. Zrušený výsledek neobnoví mandát prezidenta. Přijetí nové ústavy ukončí původní postup i rozpracovanou nominaci. Samostatnou volbu prezidenta systém ve stejné době nevyhodnotí podruhé.

- V **Guyaně** [článek 177 ústavy](https://parliament.gov.gy/documents/documents-laid/9249-constitution_of_guyana_1980.pdf#page=81) spojuje kandidaturu na prezidenta s kandidátní listinou. Vítězí označená listina s nejvyšším součtem hlasů. Pořadí podle počtu křesel může být jiné. Při shodě rozhodne los. [Výchozí volby](https://data.ipu.org/election-summary/HTML/2135_97.htm) proběhly v prosinci 1997. [Článek 70](https://parliament.gov.gy/documents/documents-laid/9249-constitution_of_guyana_1980.pdf#page=26) vymezuje pětileté období. [Pozdější změna článku 90](https://staging.ccj.org/wp-content/uploads/2023/03/2018_CCJ_17_AJ.pdf#page=19) se do výchozího světa automaticky nepřebírá.
- Na **Kiribati** [články 32 až 35 ústavy](https://www.constituteproject.org/constitution/Kiribati_1995) spojují přímou volbu s nominací tří až čtyř poslanců. Pro [období kolem roku 2000](https://www.rangevoting.org/ReillySCSS.pdf#page=13) používá hra při více zájemcích pořadí se čtyřmi, třemi, dvěma a jedním bodem. Při přímém hlasování rozhoduje prostá převaha hlasů. Jeden držitel může úřad vykonávat nejvýše třikrát. Stejnou stranu potom může zastupovat jiný poslanec. Výchozí politická příslušnost a druhé období vycházejí z [přehledu IPU](https://data.ipu.org/election-summary/HTML/2169_98.htm) a [prezidentské volby z listopadu 1998](https://en.wikipedia.org/wiki/1998_Kiribati_presidential_election). Při [ztrátě důvěry](https://www.president.gov.ki/government-of-kiribati/cabinet.html) musí návrh podpořit většina celé sněmovny. Následuje dočasná správa a nové volby obou institucí.

Model pracuje s příslušností, počtem způsobilých mandátů a odlišnými kandidaturami uvnitř jedné skupiny. Při změně držitele se počítání období obnoví. Hra nesleduje individuální kariéry po odchodu z úřadu. Zastoupení jmenovaných členů a členů z titulu funkce v souhrnné položce je z nominace vyřazeno. Složení kandidátek, šedesátidenní příprava přímé volby, rozřešení rovnosti při nominaci a opakování nerozhodného přímého hlasování po dvou týdnech jsou zjednodušené předpoklady. Podrobnější [právní rozbor](https://radar.brookes.ac.uk/radar/file/b9778f10-23ec-423e-8210-300045fd00c4/1/Kiribati%20Report.pdf#page=4) popisuje také vývoj nominačního systému.

## Přímé a vyrovnávací mandáty

Volič může podpořit místního kandidáta a jinou stranickou kandidátku. Do poměrného nároku vstupují hlasy pro kandidátku. Šanci na přímý mandát ovlivňují místní organizace, důvěryhodnost a podpora osobností. Hra sleduje příslušnost ke straně. V jednomandátových obvodech používá u smíšené volby kubickou reakci na poměr podpory, která zohledňuje soustředění hlasů na nejsilnější místní kandidáty. Jde o aproximaci uvnitř regionu. Úspěch v obvodu se posuzuje odděleně od vstupu do poměrné části.

| Systém na začátku hry | Přímé mandáty | Pravidlo pro doplnění |
| --- | ---: | --- |
| [Německo](<https://www.bundestag.de/resource/blob/189474/Datenhand_vt.pdf#page=12>) | [299](<https://www.bundeswahlleiterin.de/service/glossar/w/wahlkreise.html>) | Celostátně alespoň 5 % nebo [tři přímé mandáty](<https://www.bundeswahlleiterin.de/service/glossar/g/grundmandatsklausel.html>). [Hareova–Niemeyerova metoda](<https://www.bundeswahlleiterin.de/service/glossar/h/hare-niemeyer.html>) nejprve rozdělí [598 míst](<https://www.bundestag.de/resource/blob/189474/d4a60262beb39ee88d2b8b2e83902a37/datenhand_vt-data.pdf#page=124>) mezi strany, následně mezi jejich zemské listiny. Přebytek přímých vítězství zůstává dané zemi. |
| [Nový Zéland](<https://www.electionresults.govt.nz/electionresults_1999/e9/html/e9_partI.html>) | 67 | [Alespoň 5 % nebo jedno vítězství](<https://www.legislation.govt.nz/act/public/1993/0087/128.0/DLM308531.html>). Celostátně [Sainte-Laguë](<https://electionresults.govt.nz/sainte_lague.html>) pro 120 míst. Případná přímá vítězství nad poměrný nárok zůstávají straně. |
| [Bolívie](<https://www.oep.org.bo/wp-content/uploads/2017/04/Atlas_Electoral_tomo-I_Cap_III-1.pdf#page=5>) | 68 | [Přes 3 % celostátně](<https://www.gacetaoficialdebolivia.gob.bo/normas/verGratis_gob/21806>). D’Hondtův přepočet v každém z devíti departementů zachová všechna přímá vítězství na úkor nejnižších podílů listin. Komora má 130 míst. |
| [Švédsko](<https://www.riksdagen.se/sv/dokument-och-lagar/dokument/svensk-forfattningssamling/vallag-1997157_sfs-1997-157/>) | 310 pevných | [29 vícemandátových obvodů](<https://users.mai.liu.se/laral26/Val/Data/1998/riksdag.html>) rozděluje místa s prvním dělitelem 1,4. Alespoň 4 % celostátně dávají nárok i na 39 vyrovnávacích míst. Alespoň 12 % v obvodu stačí pro přístup k jeho pevným mandátům. |

Německá sněmovna při startu zachovává [656 běžných a 13 převislých mandátů](<https://www.bundeswahlleiterin.de/service/glossar/u/ueberhangmandate.html>). Zmenšení od dalšího volebního období vychází ze zákonů přijatých v letech 1996 a 1998. Změny zákonů přijaté po začátku hry se automaticky nepřebírají. Velikost komory se po každém úplném hlasování počítá znovu. Mimořádná místa se nepřenášejí. Ověření novozélandského přepočtu používá 2 065 494 platných stranických hlasů a 67 vítězů z roku 1999. Očekávané mandáty všech sedmi zastoupených stran čte test odděleně z výchozího katalogu.

Zjednodušení zahrnují společnou německou frakci CDU/CSU, absenci individuálních kandidátů mimo seznamy, promítnutí novozélandských obvodů do regionů podle počtu oprávněných voličů a samostatný výpočet hlasu pro bolivijskou listinu podle stranických preferencí. Ve Švédsku se mandáty přerozdělují podle aktuálního počtu voličů. V regionech s více obvody se uvnitř regionu zachovávají poměry oprávněných voličů z výchozího období a stejný poměr podpory, každý obvod přiděluje místa zvlášť. Hra nevyžaduje dělení mapy na menší regiony. Výsledky starší volby zůstávají zobrazené podle pravidel tehdejšího hlasování.

## Reprodukce

Z kořene repozitáře lze bez připojení ověřit souhrn referenčních údajů a vyhodnotit [běhy režimů](world-regimes.md) se zapnutými událostmi.

```sh
python3 scripts/test-cabinet-calibration.py
python3 scripts/cabinet-calibration.py
python3 scripts/cabinet-calibration.py .local/regime-audit-*.jsonl
```

Soubor `cabinetYear` uvnitř každého ročního záznamu obsahuje události daného roku. Obecné čítače `ballots` a `terms` jsou naproti tomu kumulativní za všechny země. K výběru kratšího období slouží například přepínač `--until 2004`.

Pro samostatnou kontrolu extrakce se původní soubory ukládají do pracovního adresáře. Vývojové vydání se může na serveru změnit. Před porovnáním je třeba zkontrolovat verzi a součty SHA-256.

```sh
mkdir -p .local/parlgov
base=https://www.parlgov.org/data/parlgov-development_csv-utf-8
curl -fsSL "$base/view_election.csv" -o .local/parlgov/elections.csv
curl -fsSL "$base/view_cabinet.csv" -o .local/parlgov/cabinets.csv
sha256sum .local/parlgov/elections.csv .local/parlgov/cabinets.csv
python3 scripts/cabinet-calibration.py --reference .local/parlgov/observations.csv \
  --extract .local/parlgov/elections.csv .local/parlgov/cabinets.csv
cmp .local/parlgov/observations.csv docs/calibration/cabinet-benchmark.csv
```

| Tabulka | SHA-256 |
| --- | --- |
| view_election | `4b318c36b1cbe8de74af4a3ca77295f86dd420bbba74b5d24099923fee99ac64` |
| view_cabinet | `bd39f73335e8bc49c00d5000ab5a68e7a8c41ca0eb17d8c89ff6d05ba93e6063` |
