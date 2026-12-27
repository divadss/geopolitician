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

## Kabinety jmenované prezidentem

Zvláštní postup používá na začátku hry 22 zemí. Přímá volba prezidenta sama o sobě neurčuje, kdo získá důvěru sněmovny. U povinného hlasování se započítávají hlasy ke dni rozhodnutí. Dočasně nefunkční komora rozhodnutí odloží. Bez povinné investitury se nevytvářejí údaje o počtu hlasů pro jmenování.

| Země | Pravidlo platné na začátku hry a jeho zjednodušení | Podklady |
| --- | --- | --- |
| ARM | Předložení programu do 20 dnů, důvěra při absenci většiny proti. Ve výchozí koalici je blok Jednota. | [úprava](https://landwise-production.s3.amazonaws.com/2022/03/Armenia_Constitution_1995.pdf#page=10) · [kabinet](https://www.elibrary.imf.org/view/journals/002/2002/073/article-A001-en.xml) |
| BFA | Bez automatické investitury. Rok po neúspěšné nedůvěře se omezení pro signatáře přibližuje společnou prodlevou. | [úprava](https://landwise-production.s3.amazonaws.com/2022/03/Burkina-faso_Constitution_1991_FRENCH-1.pdf#page=22) · [kabinet](https://www.thenewhumanitarian.org/report/4422/burkina-faso-ouedraogo-returns-prime-minister) |
| BLR | Premiéra schvaluje dolní komora do dvou týdnů. Po dvou zamítnutích lze jmenovat dočasného předsedu vlády a rozpustit sněmovnu. Ochrana první rok platí i při neúspěšných nominacích. Volby do tří měsíců se v modelu konají po 75 dnech. Schvalování programu a roční ochrana před nedůvěrou začínají investiturou. | [čl. 106](https://www.venice.coe.int/webforms/documents/default.aspx?pdffile=CDL%281996%29090-e#page=27) · [čl. 91, 94 a 97](https://constituteproject.org/constitution/Belarus_2004) · [lhůty](https://cses.org/datacenter/module1/macro/BLR_2001_Macro.pdf#page=12) |
| CAF | Vláda požádá o důvěru nadpoloviční většiny všech členů. | [úprava](https://mjp.univ-perp.fr/constit/cf1995.htm) |
| CMR | Dvě třetiny pro odvolání. Vládní tábor tvoří zastoupené kluby CPDM a UNDP, malou neidentifikovanou frakci nezapočítáváme. | [úprava](https://www.assnat.cm/images/The_constitution.pdf#page=18) · [kabinet](https://2009-2017.state.gov/j/drl/rls/hrrpt/1999/231.htm) |
| DJI | Prezident řídí kabinet bez parlamentní investitury. RPP a FRUD mají v datech společný klub. | [úprava](https://www.presidence.dj/page/la-constitution-de-la-republique-de-djibouti) · [kabinet](https://documents1.worldbank.org/curated/en/458211468245383445/pdf/Djibouti000Pub0nd0poverty0reduction.pdf#page=113) |
| DZA | Schválení programu, nové pověření po prvním neúspěchu a nové volby po druhém. Pro odvolání jsou třeba dvě třetiny. | [úprava](https://mjp.univ-perp.fr/constit/dz1996.htm) · [výklad](https://mjp.univ-perp.fr/constit/dz1996c.htm) |
| EGY | Vrácení věci sněmovně a možnost referenda po opětovném vyslovení nedůvěry podle čl. 127. Model slučuje dílčí jednání po druhém hlasování. | [úprava](https://clr.africanchildforum.org/Legislation%20Per%20Country/Egypt/egypt_constitution_1980_en.pdf#page=16) · [kabinet](https://en.wikipedia.org/wiki/Ebeid_Cabinet) |
| GAB | Hlasování o programu nadpoloviční většinou členů. Na začátku vládne PDG. | [úprava](https://journal-officiel.ga/1436-droit-gabonais/1437-constitution/1416-constitution-de-la-republique-gabonaise-/) · [kabinet](https://aceproject.org/ero-en/regions/africa/GA/gabon-rapport-de-la-mission-d2019observation-3/at_download/file#page=3) |
| HTI | Podle čl. 137 a 158 má přednost parlamentní většina a je třeba souhlas obou komor. Čl. 129-2 až 129-6 dovolují vyslovit nedůvěru v jedné komoře, nejvýše jednou za rok. Z 83 křesel v lednu není obsazeno žádné. Senát má 27 míst. | [úprava](https://constitutionnet.org/sites/default/files/Haiti%20Constitution%201987.pdf#page=22) · [komory](https://archive.ipu.org/parline-e/reports/arc/2137_00.htm) · [komory](https://data.ipu.org/election-summary/HTML/2138_00.htm) |
| KAZ | Ústava ve znění z roku 1998 vyžaduje souhlas s premiérem a dvě třetiny v každé komoře pro nedůvěru. Senát má 39 míst. Podíly klubů modelují i sedm jmenovaných členů. | [úprava](https://www.constituteproject.org/constitution/Kazakhstan_1998?lang=en) · [komory](https://www.justice.gov/eoir/media/318756/dl?inline=#page=17) |
| KGZ | O souhlasu s premiérem a o nedůvěře dvěma třetinami rozhoduje Sněmovna lidových zástupců. Po obnově přejde rozdělení míst v komorách z 35 a 70 na 60 a 45. | [úprava](https://www.bayefsky.com/reports/kyrgyzstan_cedaw_c_kgz_1_1998.pdf#page=9) · [výklad](https://eprints.oa.edu.ua/id/eprint/9417/1/constitutional%20referendum%20in%20Kyrgyzstan%20.pdf#page=8) · [výklad](https://krasinskiy.ru/Baglai.pdf#page=713) · [komory](https://cdn.osce.org/sites/default/files/f/documents/a/9/15803.pdf#page=4) |
| LKA | Prezident vybírá podle vyhlídky na důvěru sněmovny. Na začátku tvoří vládu Lidová aliance a Muslimský kongres. Nezávislý podporovatel se nezapočítává do vlády. | [úprava](https://www.parliament.lk/files/pdf/constitution/1978ConstitutionWithoutAmendments.pdf#page=16) · [kabinet](https://archive.ipu.org/parline-e/reports/arc/2295_94.htm) · [kabinet](https://www.parliament.lk/en/members-of-parliament/mp-profile/2069) |
| MDG | Podle čl. 94 jsou pro vyslovení nedůvěry třeba dvě třetiny. První vládní klub je AREMA. | [úprava](https://mjp.univ-perp.fr/constit/mg1998.htm) · [kabinet](https://www.lemonde.fr/archives/article/1998/07/25/madagascar-le-president-didier-ratsiraka-a-annonce-la-nomination-de-tantely-andrianarivo-au-poste-de-premier-ministre_3669655_1819218.html) |
| MOZ | Prezident řídí vládu s předsedou vlády v koordinační roli. Příslušnost k FRELIMO odpovídá výchozím údajům o exekutivě. | [úprava](https://aceproject.org/ero-en/regions/africa/MZ/Constitution%20of%20Mozambique%201990.pdf/at_download/file#page=23) · [kabinet](https://digitallibrary.un.org/nanna/record/569301/files/CEDAW_C_MOZ_1-2-EN.pdf?registerDownload=1&version=1&withMetadata=0&withWatermark=0#page=5) |
| NAM | Čl. 39 umožňuje odvolat jednotlivého ministra většinou poslanců. Kabinet a prezidentské období přitom pokračují. | [úprava](https://mawlr.gov.na/documents/268157/1044711/Namibia_Constitution%2Blatest%2Bed.pdf/b75f3931-0738-60ff-754a-0cf5f31ff248?download=true&t=1657611312283#page=34) · [kabinet](https://mg.co.za/news/south-africa/1999-03-28-namibian-cabinet-reshuffle/) |
| RUS | Podle čl. 109, 111, 116 a 117 před reformou z roku 2020 je po třech neúspěších premiér jmenován a sněmovna rozpuštěna. U nedůvěry má význam opakování do tří měsíců. První rok omezuje rozpuštění po nedůvěře, posledních šest měsíců prezidentského mandátu chrání sněmovnu i při neúspěšných nominacích. | [úprava](https://faolex.fao.org/docs/pdf/rus127839E.pdf#page=24) · [výklad](https://www.crteducazione.org/wp-content/uploads/2025/03/RUS_Constitution_1993_EN.pdf#page=21) |
| TGO | Ústava z roku 1992 v čl. 98 vyžaduje dvě třetiny a současný návrh nástupce. V modelu se určuje jeho politická příslušnost. | [úprava](https://mjp.univ-perp.fr/constit/tg1992.htm) · [kabinet](https://data.ipu.org/election-summary/HTML/2315_99.htm) |
| TJK | Prezidentský dekret o obsazení kabinetu podléhá parlamentnímu schválení. Při prvních volbách podle přijaté změny nahradí komoru se 181 místy dvě komory s 63 a 33 místy. | [úprava](https://www.ecoi.net/en/file/local/1048720/1504_1217939026_constitution-of-the-republic-of-tajikistan-last-amended-1999.pdf#page=11) · [výklad](https://web.mid.tj/en/main/view/72/constitution-of-the-republic-of-tajikistan) · [komory](https://digitallibrary.un.org/record/460783/files/671236-EN.pdf#page=291) |
| TUN | Nadpoloviční většina odvolá kabinet. Druhé úspěšné vyslovení nedůvěry v témže období otevírá při dvoutřetinové většině možnost rozpuštění. | [úprava](https://www.justice.gov.tn/fileadmin/medias/ministere/musee/repertoire_musee/Constitution_de_la_republique_tunisiennefr.pdf#page=15) · [kabinet](https://data.ipu.org/election-summary/HTML/2321_99.htm) |
| TWN | Úprava z roku 1997 umožnila jmenovat předsedu vlády bez předchozího souhlasu parlamentu. Po vyslovení nedůvěry je na rozhodnutí o rozpuštění deset dnů. | [úprava](https://english.president.gov.tw/page/93) · [kabinet](https://history.ey.gov.tw/en/director/?director=26) |
| UKR | Souhlas sněmovny s premiérem, ochrana po schválení programu po dobu jednoho roku podle čl. 87. Samostatné projednání programu se slučuje s investiturou. | [úprava](https://www.verfassungen.net/ua/verf96.htm) |

Samostatný premiér může podat demisi bez hlasování o nedůvěře. Výměna vedení jeho strany zvyšuje pravděpodobnost odchodu v měsíci sjezdu. Po dvou letech roste také pravděpodobnost dobrovolného odchodu, podle soudržnosti klubu a sporů v kabinetu. U nového parlamentu se odsloužená doba premiéra nevynuluje. Jestliže přesný začátek výchozího mandátu chybí, kalendář používá datum výchozího parlamentu. Strana může zůstat u moci i po výměně premiéra.

Modelové jsou délka konzultací uvnitř zákonných lhůt, disciplína členů klubu, volba náhradní strany, podpora v referendu a pravděpodobnost, že prezident použije své oprávnění. Kde není znám jmenovitý rozpis příslušnosti zákonodárců, používá se stranická síla a složení regionálních rad. Nelze z toho odvozovat přesný historický výsledek jednotlivého hlasování. Obměna horní komory používá interval mezi dílčími volbami. Samostatné datum obměny jednotlivých jmenovaných senátorů se nesleduje.

### Politické síly při neobsazeném parlamentu

- **Haiti.** [Průzkum z roku 1999](https://ijdh.org/wp-content/uploads/2006/01/Gallup.pdf#page=4) uvádí 22 % sympatizantů Lavalas, 17 % dalších stran a 60 % bez preference. Mezi vyjádřenými preferencemi to dává 56,41 % pro Lavalas. Zbylý poměr mezi OPL, Espace de concertation, MOCHRENA a Louvri Baryè je modelový. Zastoupení subjektů vychází z přehledů [OAS](https://www.oas.org/sap/publications/2000/moe/haiti/pbl_28_2000_eng.pdf#page=30) a [OSN](https://www.refworld.org/reference/countryrep/unsc/2000/93444). Při spuštění nemá žádná strana mandáty.
- **Súdán.** Po [rozpuštění 400členného shromáždění](https://2009-2017.state.gov/j/drl/rls/hrrpt/1999/273.htm) reprezentují kampaň vládnoucí NCP a tři [formace registrované v roce 1999](https://www.ecoi.net/en/file/local/1130562/1329_1200900369_sudan-april-2000.pdf#page=28). Modelové poměry 72, 12, 9 a 7 vyjadřují sílu organizací před uplatněním omezení kandidatur. Nepředstavují průzkum ani vyčerpávající seznam opozice.
- **Bělorusko.** [Tabulka 6 pro sněmovnu z let 1996–2000](https://palityka.org/wp-content/uploads/journal/15-2010-nezalezhnasts-ideya-i-instytuty/15-2010_02_Parliament.pdf#page=19) uvádí ze 110 členů 42,7 % straníků, z toho 21,8 % sněmovny u komunistů, 10,9 % u agrárníků a 10 % u dalších stran. V přepočtu jde o 24, 12 a 11 poslanců. Těchto posledních 11 hlasuje jednotlivě podobně jako 63 nestraníků. Vliv pozdějších změn příslušnosti je neznámý. Přesné složení jmenované části horní komory se nepředpokládá.

Programové osy těchto organizací jsou aproximace. Změny podkladů v `data/research/party-adjustments-2000.json` se promítnou příkazem `python3 scripts/political-baselines.py`. Převod výsledků na stranickou podporu se u doložené samostatné předvolební kampaně již nepoužije.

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

## Volební soutěž na začátku hry

Běžný svět při načtení oddělí výsledky pozdějších voleb, váhy jejich kandidátů, pozdější složení sněmoven, schůze o důvěře, rozpouštění komor a budoucí novely. Zůstávají rozběhnutá druhá kola, dříve vyhlášená předání úřadu a platně přijaté zákony s odloženou účinností. U novely bez data přijetí se za nejdříve známý okamžik považuje účinnost. Výslovný historický experiment zachovává původní záznamy pro porovnání. Herní server čte stejnou sadu pravidel jako výpočet voleb.

Podpora z prvního prezidentského průzkumu má váhu `exp(−počet dní / 180)`. Uváděné podíly se přepočtou na poměr hlasů mezi sledovanými kandidaturami. Zbytek váhy získávají aktuální preference, před první měsíční uzávěrkou pak výsledky předchozích voleb nebo zastoupení ve sněmovně. Předběžná registrace se nepřenáší do dalšího cyklu. Zákaz kandidatury, úmrtí a omezení počtu mandátů se kontrolují i mezi koly.

| Země | Podklady dostupné do 1. ledna 2000 | Převod do simulace |
| --- | --- | --- |
| Finsko | [Sedm registrací](<https://www.edilex.fi/saadoskokoelma/19990139.pdf#page=10>) a [intervaly z 31. prosince](<https://www.sanoraama.fi/1999/11/11/n9915presidenttikilvantilanne.htm>) | Středy intervalů po 36, 30, 19, 9 a 3 bodech, zbytek 2 a 1 pro dvě malé kandidatury. Dosavadní prezident nekandiduje. |
| Chorvatsko | [Možné nominace a pořadí podle průzkumu z 15. prosince](<https://www.rferl.org/a/1142054.html>) | Váhy 38, 32, 21 a 6 vyjadřují odhad síly čtyř politických proudů. Zastupující hlava státu nemá automatický nárok na nominaci. |
| Rusko | [Listopadový průzkum VCIOM](<https://www.brookings.edu/wp-content/uploads/2016/07/putinsrussia_chapter.pdf#page=39>) | Zachován poměr 29, 17 a 13. Dosavadní předseda vlády kandiduje samostatně, pokud stále vykonává zastupující funkci. Zastupování se nepočítá jako první zvolený mandát. |
| Tchaj-wan | [Dvě šetření z 9. až 11. prosince](<https://www.wsws.org/en/articles/1999/12/taiw-d20.pdf#page=1>) a [listopadová situace](<https://www.taipeitimes.com/News/local/archives/1999/11/08/0000009908>) | Prostý průměr šetření pro KMT, nezávislou kandidaturu a DPP činí 19, 23,15 a 23,65 bodu. Ostatní připuštěné strany mohou také nominovat. |
| Uzbekistán | [Registrace dvou kandidátů a podmínky soutěže podle OBSE](<https://cdn.osce.org/sites/default/files/f/documents/a/1/14769.pdf#page=4>) | Výchozí převahu držitele úřadu vyjadřuje modelový poměr 80 ku 20. Počty odevzdaných hlasů z ledna do něj nevstupují. |

U nestranické sněmovny bez aktivních stran lze nominovat jednotlivce. Při vyčerpání mandátu soutěží dvě nové kandidatury. Rozhodují podpora vlády, důvěra a občanská podpora systému. Nestranický režim se nezapne prostým zákazem opozičních stran. V přehledech se ukazuje pouze politická příslušnost nebo nezávislá kandidatura.

### Spojené státy a politické skupiny bez mandátu

V letech s volbou přes sbor volitelů se státní primárky mohou konat už v prvním cyklu. Jednotka se do přidělení delegátů započítá jen jednou za cyklus. Znovunačtení měsíce počet nezvýší. Simulace používá velikost sboru volitelů jako společnou stupnici pro porovnání podpory uvnitř stran. Skutečné počty delegátů stranických sjezdů se liší.

[Součet FEC za rok 1998](<https://www.fec.gov/resources/cms-content/documents/FederalElections98_1998VotesCastfortheHouse.pdf#page=4>) dává 31 572 344 hlasů pro demokraty, 32 024 475 pro republikány a 2 522 662 pro ostatní. [Podrobnější soupis](<https://www.electionstracker.com/united-states/1998-house-of-representatives>) rozlišuje čtyři celostátní kandidující strany bez mandátu s alespoň 0,1 % hlasů. Pro ně se do první kampaně přenáší 880 024, 239 173, 195 015 a 70 932 hlasů pro libertariány, reformisty, stranu přírodního zákona a zelené. Rozdíly v zatřídění dalších malých kandidatur a zápisů na lístek se na nové strany nepřevádějí. Poměr hlavních dvou stran se normalizuje až při sestavení první kampaně. Rozdělení křesel v Kongresu se změní až volbou.

Rozhraní odděluje aktuálně způsobilá uskupení, registrované kandidatury a účastníky druhého kola. U zahájené volby zveřejní potvrzené podíly z prvního kola. Před hlasováním nezobrazuje váhy použité pro výpočet výsledku.

## První řádný termín a již vyhlášené volby

Hra odděluje poslední volby před začátkem simulace, dříve vyhlášený termín, konec mandátu a později zaznamenané výsledky. Termín ve srovnávací řadě může být důsledkem krize, ústavní novely nebo jednání, které ještě neproběhlo. Změna měsíce i roku všech těchto termínů v testu ponechá kalendář živého světa beze změny. Upozornění `KnownBy` určuje, ke kterému dni byl podklad doložen. `Provisional` odlišuje modelovou volbu dne uvnitř povolené lhůty od vypsaného hlasování. Obojí může změnit domácí vývoj.

- U pevného zákonného okna se vychází z měsíce a týdne hlasování. [Mexiko](https://portalanterior.ine.mx/archivos2/Normateca/COFIPE.pdf#page=9) má pro oba mandáty první červencovou neděli. [Jižní Korea](https://elaw.klri.re.kr/kor_service/lawViewMultiContent.do?hseq=256) používá první čtvrtek po dni 50 dní před koncem funkčního období. [Zákon o ruské Dumě z června 1999, článek 5](https://base.garant.ru/180611/) určuje první neděli po uplynutí mandátu. Pozdější změna zákona proto v běžném světě neurčuje prosincový týden. Výjimky pro svátky model nerozlišuje.
- Když chybí pevné okno, použije se blízký obvyklý den v týdnu. U maximální délky mandátu se v takovém případě volí poslední příslušný den nejpozději k výročí. Po mimořádném hlasování se uplatní pravidlo příslušné ústavy o zachování řádného termínu. Pro prošlý mandát bez známé výzvy se počítá s 90 dny přípravy. Rozpuštění komory a odklady se vyhodnocují zvlášť.
- Začíná-li hra během druhého kola nebo čekání na nástup již zvoleného představitele, následující období se odvozuje od rozběhnutého hlasování či potvrzeného předání. U průběžně volených prezidentů bez pevného dne přísahy se vychází ze začátku stávajícího mandátu. Nástup může proběhnout až po vyhlášení výsledku. Zpoždění nesmí samočinně prodloužit dočasný výkon funkce o celý rok.

### Které termíny byly dostupné před startem

Podklady pro parlamentní kalendář obsahují [Chorvatsko](https://cdn.osce.org/sites/default/files/f/documents/e/5/15667.pdf#page=10), [Haiti](https://archive.ipu.org/parline-e/reports/arc/2137_00.htm), [Írán](https://digitallibrary.un.org/record/299552/files/A_54_365-EN.pdf#page=11), [Kyrgyzstán](https://data.ipu.org/election-summary/HTML/2174_00.htm), [Tádžikistán](https://cdn.osce.org/sites/default/files/f/documents/7/4/68215.pdf#page=2), [Salvador](https://revistas.uca.edu.sv/index.php/eca/article/download/5763/5710/17992#page=1), [Surinam](https://retro.nrc.nl/W2/Nieuws/1999/07/16/Vp/kort.html) a [Peru](https://cidh.oas.org/countryrep/peru2000sp/capitulo4.htm). Peru má společné prezidentské a parlamentní hlasování. V Haiti se vychází z ohlášeného 19. března. Odklad na květen nebyl k počátku hry rozhodnutý.

Do prezidentského kalendáře vstupují [vyhlášení chorvatských voleb 22. prosince](https://odihr.osce.org/sites/default/files/f/documents/0/f/15669.pdf#page=3), [prosincový dekret Senegalu](https://www.lexenegal.sn/decision/conseil-constitutionnel-20000128-1-e-2000), [registrace v Uzbekistánu](https://cdn.osce.org/sites/default/files/f/documents/a/1/14769.pdf#page=4), [druhá dubnová neděle v Gruzii](https://constitutionnet.org/sites/default/files/Georgia%20Constitution.pdf#page=22) a [prosincové hlasování v Kazachstánu](https://www.gov.kz/org/kostanai-memleket-satyp-alu/documents/details/41079?lang=en). U přímého hlasování se termín převzetí mandátu v katalogu může opírat o obvyklou délku předání. Přesná délka sčítání hlasů a povolebních sporů není známá dopředu.

U následujících situací je předem daný důvod k volbám, přesný termín se v modelu dopočítává nebo volí uvnitř historicky doložitelného období.

| Případ | Základ výpočtu |
| --- | --- |
| [Bosna a Hercegovina](https://data.ipu.org/election-summary/HTML/2039_98.htm) | Dvouletý přechodný volební cyklus po Daytonu. Další mandát závisí na platné ústavě a nových reformách. |
| [Bělorusko](https://data.ipu.org/election-summary/HTML/2027_00.htm) | Přestavba komory na podzim 1996, [prodloužení prezidentského mandátu](https://odihr.osce.org/sites/default/files/f/documents/4/7/14757.pdf#page=4) a [lhůta v článku 81](https://www.venice.coe.int/webforms/documents/default.aspx?pdffile=CDL%281996%29090-e#page=15). |
| [Guyana](https://data.ipu.org/election-summary/HTML/2135_01.htm) | Nejzazší termín podle dohody z Herdmanstonu, před pozdějším odkladem. |
| [Ekvádor](https://www.oas.org/sap/publications/1998/moe/ecuador/pbl_17_1998_spa.pdf#page=16) | V lednu 2003 končí prodloužené období z roku 1998. Obojí volby mají společný podzimní termín s prostorem pro druhé kolo. |
| [Paraguay](https://www.mic.gov.py/wp-content/uploads/2024/12/constitucion.pdf#page=34) | Nová volba 90 až 120 dní před 15. srpnem. Zastupování po uvolnění úřadu neobnovuje celé pětileté období. |
| [Rusko](https://www.democracy.ru/english/library/comments/presidential_el_calendar_2000.html) | Po rezignaci na konci roku 1999 má volba proběhnout do tří měsíců. Hra uvažuje poslední neděli dostupného období. |
| [Venezuela](https://www.oas.org/sap/publications/2000/moe/venezuela/pbl_30_2000_spa.pdf#page=36) | Přechodná úprava z 22. prosince 1999 vyžaduje novou volbu orgánů. Šest měsíců na přípravu je modelová lhůta. |
