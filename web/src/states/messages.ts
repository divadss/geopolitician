import { language } from '../format'
import { t } from '../observer/locale'

// The simulation returns the reason attached to the live condition. Keep
// unfamiliar messages readable if a newer server adds another condition.
const english: Record<string, string> = {
  'Ústava připouští válku pouze při napadení nebo společné obraně.': 'The constitution allows war only in self-defence or collective defence.',
  'Ústava neumožňuje samostatné vyhlášení války.': 'The constitution does not allow an independent declaration of war.',
  'Země nemá pravomoc vyhlásit mobilizaci.': 'The country cannot order mobilization independently.',
  'Tento návrh už nelze spolupodepsat.': 'This proposal may no longer be signed.',
  'Potvrďte vyhlášení války a jeho následky.': 'Confirm the declaration of war and its consequences.',
  'Vyberte jiný existující stát.': 'Choose another existing country.',
  'S touto zemí už probíhá válka.': 'You are already at war with this country.',
  'Nelze vyhlásit válku členu vlastní federace.': 'You cannot declare war on another member of your federation.',
  'Region lze vybrat jen pro územní cíl.': 'Only a territorial objective can specify a region.',
  'Vyberte platný válečný cíl.': 'Choose a valid war aim.',
  'Vyberte cílový pohraniční region.': 'Choose the target border region.',
  'Vybraný region neleží na společné pozemní hranici.': 'The selected region is not on the shared land border.',
  'K vybranému regionu nevede volný přechod. Ověřte okupaci, správu a sporná území na obou stranách hranice.':
    'No crossing to this region is available. Check occupation, administration and contested territory on both sides.',
  'Sněmovna pověří sestavením vlády premiéra. Kabinet bude potřebovat její důvěru.':
    'The assembly appoints a prime minister. The cabinet needs its confidence.',
  'Výkonná moc připadne prezidentovi. O dalším mandátu rozhodnou voliči přímo.':
    'The president leads the executive. Voters decide the next term directly.',
  'Prezident se o výkonnou moc podělí s premiérem odpovědným sněmovně.':
    'The president shares executive power with a prime minister accountable to the assembly.',
  'Prezidenta s výkonnými pravomocemi bude volit sněmovna.':
    'The assembly elects the president who leads the executive.',
  'Vládu převezme kolektivní rada. Její předseda má při rozhodování jeden hlas.':
    'Executive power passes to a council. Its chair has one vote.',
  'Panovník přijme ústavní omezení. O složení vlády rozhodne většina ve sněmovně.':
    'The monarch accepts constitutional limits. An assembly majority determines who governs.',
  'Panovník povede vládu. Na přijímání zákonů se bude podílet také sněmovna.':
    'The monarch leads the government and shares legislative power with the assembly.',
  'Panovník získá nejvyšší výkonnou i zákonodárnou pravomoc. Korunu zdědí jeho nástupce.':
    'The monarch holds supreme executive and legislative authority. The crown passes to an heir.',
  'O držiteli koruny rozhodne sbor volitelů. Po uvolnění trůnu se volba zopakuje.':
    'A college of electors chooses the monarch and reconvenes when the throne falls vacant.',
  'Vládnoucí rod svěří výběr panovníka rodové radě. Ta rozhodne i o nástupnictví.':
    'The ruling family entrusts the choice of monarch and succession to a family council.',
  'Členské monarchie se budou střídat v čele federace. Společný kabinet povede premiér.':
    'Member monarchies take turns holding the federal crown. A prime minister leads the joint cabinet.',
  'Vládní hnutí zajistí prezidentovi převahu v úřadech. Opozice bude soutěžit v nerovných podmínkách.':
    'The governing movement gives the president control of public offices. The opposition faces an uneven contest.',
  'Jediná strana získá výsadní postavení. O jejím vedení bude rozhodovat sjezd.':
    'One party gains exclusive power. Its congress chooses the leadership.',
  'Velitelé vytvoří vojenskou radu. Její předseda bude pro zásadní rozhodnutí potřebovat souhlas ostatních členů.':
    'Commanders form a military council. Major decisions need the backing of its members.',
  'Výkonná i zákonodárná moc se soustředí v rukou jediného vůdce bez pevného konce mandátu.':
    'A single leader takes executive and legislative power for an indefinite term.',
  'Nejvyšší pravomoc získá duchovní rada, která zvolí svého předsedu a bude přezkoumávat zákony.':
    'A religious council assumes supreme authority, elects its chair and reviews legislation.',
  'Tato událost nevede ke zvolené formě vlády. Vyberte jinou událost.':
    'This event cannot lead to the selected government. Choose another event.',
  'Pro vybrané území není tato událost dostupná.': 'This event is unavailable for the selected territory.',
  'Neznámá forma vlády.': 'Unknown form of government.',
  'Obyvatelé předali místním úřadům žádost o zveřejnění pravidel předání správy.':
    'Residents asked the local offices to publish the rules for the handover.',
  'Místní organizace žádá civilní dohled nad posádkou a záruky pro opozici.':
    'The local party organisation demanded civilian oversight of the garrison and safeguards for the opposition.',
  'Místní organizace odmítla převod obecních pravomocí na ústřední úřady.':
    'The local party organisation opposed transferring municipal powers to the central government.',
  'Místní organizace podpořila zachování regionální samosprávy.':
    'The local party organisation backed continued regional autonomy.',
  'Místní organizace žádá záruky pro občany mimo státní církev.':
    'The local party organisation sought guarantees for people outside the state religion.',
  'Místní organizace požaduje zachování soukromých smluv při přechodu na státní řízení ekonomiky.':
    'The local party organisation asked that private contracts be honoured as the economy comes under state control.',
  'Místní organizace spojila podporu nové vlády s omezením pravomocí hlavy státu.':
    'The local party organisation made its support conditional on limits to the powers of the head of state.',
  'Místní organizace přijala výsledek hlasování a nabídla součinnost při předání úřadů.':
    'The local party organisation accepted the ballot result and offered to help with the handover.',
  'Místní organizace požádala o zastoupení ve výboru pro předání správy.':
    'The local party organisation requested a seat on the handover committee.',
  'V regionu nezůstala volná pozemní jednotka. Místní úřady převzaly přípravu ostrahy budov.':
    'With no available ground unit in the region, local officials took charge of arranging security for public buildings.',
  'Část posádky podpořila převrat. Zástupci důstojníků jednají o velení ostatním jednotkám.':
    'Part of the garrison backed the coup. Officers opened negotiations over command of the other units.',
  'Po přesunu jednotek se výbor pro převrat musel obejít bez části původně přislíbené podpory.':
    'After troop movements, the coup committee lost some of its pledged support.',
  'Kvůli nedoplatkům státní pokladny požádala posádka o záruky včasné výplaty žoldu.':
    'With the treasury in arrears, the garrison sought guarantees of timely pay.',
  'Posádka trvá na rozkazech původního velení. Předávací výbor jedná o odchodu jednotek.':
    'The garrison insisted on orders from its original command. The handover committee opened talks on withdrawal.',
  'Posádka si vyžádala pravidla pro odvedence s bydlištěm za novou hranicí.':
    'The garrison requested guidance on conscripts living across the new border.',
  'Obě správy se s posádkou dohodly na společné inventuře zařízení.':
    'The two administrations and the garrison agreed on a joint inventory of facilities.',
  'Velení ověřuje, které jednotky přijmou přísahu nové vládě.':
    'Command began checking which units would swear allegiance to the new government.',
  'Po výpadcích dodávek požádaly obchodní firmy o zajištění plateb před další expedicí.':
    'After supply disruptions, trading firms requested payment guarantees before further shipments.',
  'Obchodní firmy požádaly o potvrzení měny pro vypořádání starších faktur.':
    'Trading firms requested confirmation of the currency for outstanding invoices.',
  'Dopravci požádali o průjezd novou hranicí. Bez dohody nelze počítat s volným tranzitem.':
    'Carriers requested border access. Free transit requires an agreement.',
  'Dopravci využili dohodu o tranzitu k přípravě přepravních dokladů.':
    'Carriers used the transit agreement to prepare freight documents.',
  'Dodavatelé žádají jednotné celní doklady pro příští dodávky do regionu.':
    'Suppliers called for consistent customs documents for deliveries to the region.',
  'Odběratelé si vyžádali potvrzení původu zboží z nového státu.':
    'Buyers requested proof of origin for goods from the new state.',
  'Přístavní správa zveřejnila pravidla odbavení pro místní přepravce.':
    'The port authority published clearance rules for local carriers.',
  'Místní úřady otevřely registraci podniků podle nových pravidel.':
    'Local offices opened business registration under the new rules.',
  'Tento zákon už nelze podepsat ani vrátit.': 'This bill can no longer be signed or returned.',
  'Nabídka už není platná pro tento úřad.': 'The current office can no longer respond to this proposal.',
  'Založení strany vyžaduje patnáct bodů politického kapitálu.': 'Registration requires 15 points of political capital.',
  'Byl vyčerpán limit mandátů.': 'The term limit has been reached.',
  'Nejprve vstupte do strany nebo založte vlastní.': 'Join or register a party first.',
  'Neplatné hlášení.': 'Invalid report.',
  'Stát už není v této větvi dostupný.': 'The state is no longer available on this branch.',
  'Neplatné rozhodnutí.': 'Invalid decision.',
  'Toto hlášení už není dostupné.': 'The report is no longer available.',
  'O přezkum může požádat pouze zakladatel po skrytí názvu nebo vlajky.': 'Only the founder may appeal a hidden name or flag.',
  'Původní zemi musí zůstat alespoň jeden region.': 'The parent country must retain a region.',
  'Oběma zemím musí zůstat alespoň 10 000 obyvatel.': 'Each country must retain at least 10,000 residents.',
  'Region je pod kontrolou hráčského státu nebo je již rezervován.': 'A player state already controls or has reserved this region.',
  'Region mezitím převzal jiný hráčský stát.': 'Another player state took control before independence.',
  'Místní správa zatím nemá většinu nebo dost pravomocí.': 'Local officials lack majority support or the authority to govern.',
  'Z hráčského státu nelze koupit další odtržení.': 'Credit-funded secession is disabled in player states.',
  'V této zemi už probíhá příprava odtržení.': 'Another separation is already in progress here.',
  'Od posledního placeného odtržení musí uplynout rok.': 'A year must pass after the last credit-funded separation.',
  'Svrchovanost původní země není vyřešena.': 'The sovereignty of the parent country is disputed.',
  'Region je pod jinou správou nebo má sporný právní status.': 'This region has a different administration or a disputed legal status.',
  'V regionu probíhají boje nebo se o něj vede spor.': 'This region is contested or under attack.',
  'Právě se rozhoduje o postavení tohoto regionu.': 'The legal status of this region is under review.',
  'V tomto regionu už bylo schváleno připojení k jiné zemi.': 'This region has already approved joining another country.',
  'Chybí podpora 55 % hlasujících nebo účast 50 %.': 'Requires 55% support with at least 50% turnout.',
  'Ústřední vláda dosud nesouhlasí s rozdělením území.': 'The central government has not agreed to the separation.',
  'Je třeba ratifikovaný odchod členské země federace.': 'Requires a ratified withdrawal from a federation.',
  'Chybí dohoda nebo volné peníze na první splátku vyrovnání.': 'Requires an agreement and funds to pay the first instalment.',
  'Vyžaduje souhlas se vznikem státu na závislém území.': 'The region must be a dependent territory with an agreed handover.',
  'Chybí schválená dohoda s neutrálním prostředníkem.': 'Requires an agreement with a neutral mediator.',
  'Žádná dostupná mocnost nepřijala podmínky ochrany.': 'No power has accepted the terms of a guarantee.',
  'Chybí ratifikovaná mírová dohoda o nezávislosti.': 'Requires a ratified peace agreement on independence.',
  'V místě není dost vojáků ochotných podpořit převrat.': 'Too few local troops are willing to support a coup.',
  'Povstalci neovládají správní centrum s podporou místní většiny.': 'Rebels need local majority support and control of the seat of government.',
  'Ústřední moc stále funguje nebo místní úřady nevybírají daně.': 'Requires failed central authority and a local tax administration.',
  'Rotace koruny vyžaduje dohodu s další monarchií.': 'A rotating crown requires agreement with another monarchy.',
  'Pro vojenskou radu chybí dostatek vojáků v jednotkách připadávajících regionu.': 'The region would inherit too few troops to form a military council.',
  'Sídlo vlády musí ležet ve vybraném regionu.': 'Choose a seat of government within this region.',
  'Název musí mít 3 až 32 viditelných znaků.': 'Use between 3 and 32 visible characters.',
  'Název musí obsahovat alespoň tři písmena a končit písmenem.': 'Use at least three letters and end with a letter.',
  'Název se příliš podobá existujícímu nebo vyhrazenému názvu.': 'This name is too similar to an existing or reserved name.',
  'Povolena jsou písmena a mezi slovy jedna mezera, apostrof nebo spojovník.': 'Use letters separated by a single space, apostrophe or hyphen.',
  'V názvu použijte běžná písmena.': 'Use ordinary letters in the name.',
  'Zvolte název bez urážlivých výrazů.': 'Choose a name without offensive language.',
  'Vyberte některý ze vzorů vlajky.': 'Choose one of the flag patterns.',
  'Zvolte tři lépe rozlišitelné barvy.': 'Choose three more distinct colours.',
  'Tato kombinace připomíná vyhrazený symbol. Změňte vzor nebo barvy.': 'This design resembles a reserved symbol. Change the pattern or colours.',
  'Tuto vlajku už používá jiný stát.': 'Another state already uses this flag.',
  'Kreditní zásahy jsou vypnuté nebo se změnil ceník.': 'Credit purchases are disabled or pricing has changed.',
  'Tento účet už využil možnost založit vlastní stát.': 'This account has already founded a state.',
  'Žádost lze potvrdit jen v běžícím živém světě.': 'Confirm the request in the live world while it is running.',
  'Podmínky se změnily. Zkontrolujte nabídku znovu.': 'Conditions have changed. Review the current offer.',
  'Správa regionu se změnila. Obnovte nabídku.': 'The regional administration has changed. Refresh the offer.',
  'V tomto regionu nelze založit stát.': 'A state cannot be founded in this region.',
  'V této zemi není funkční státní správa.': 'There is no functioning administration in this country.',
  'Neplatná volba v zakládací listině.': 'Review the options in the charter.',
  'Neplatné meze pověření vlády.': 'Check the limits on delegated powers.',
  'Tento mandát již není platný. Aktualizujte kancelář.': 'The mandate has changed. Refresh your office.',
  'Dokument již nelze vyřídit.': 'This item can no longer be answered.',
  'Nabídka již neplatí.': 'This offer has expired.',
  'Úřad nemá pro tento krok oprávnění.': 'Your office lacks the authority for this action.',
  'Neplatné zadání nebo chybějící potvrzení rozhodnutí.': 'Check the details and confirm the decision.',
  'K vyjednávání je potřeba deset bodů politického kapitálu a hlasování.': 'Negotiation needs a vote and ten points of political capital.',
  'Dočasná vláda nemá důvěru sněmovny.': 'The caretaker government lacks parliamentary confidence.',
  'Horní komora dosud nemá platné složení.': 'The upper chamber has yet to take office.',
  'Sněmovna dosud nemá platné složení.': 'Parliament has yet to take office.',
  'O tomto návrhu už se jedná.': 'A motion on this subject is already pending.',
  'Vyčkejte na vyřízení pokynu k výdajové prioritě.': 'A decision on the spending priority is pending.',
  'Tyto pokyny už platí.': 'These instructions are already in effect.',
  'Nejprve vyřiďte otevřené záležitosti.': 'Resolve pending matters first.',
  'Nástupce zatím nepřevzal korunu.': 'The successor has yet to take the throne.',
  'Obnovovací jednání už probíhá.': 'Restoration talks are already in progress.',
  'Od vyřízení předchozí žádosti musí uplynout 90 dnů.': 'Allow 90 days after the previous petition was decided.',
  'Stát zanikl. Návrat vyžaduje obnovení svrchovanosti alespoň nad jedním regionem.':
    'The state has dissolved. A return requires restored sovereignty over at least one region.',
  'O stažení lze jednat po ukončení války v dosud okupovaném regionu bez sporu o kontrolu a bez dohody o stažení nebo předání.':
    'After the war, withdrawal talks require an occupied region with undisputed control and no agreed withdrawal or transfer.',
  'V tomto regionu nelze jednat o stažení.': 'Withdrawal talks are unavailable for this region.',
  'Ústava neumožňuje volby.': 'The constitution does not allow elections.',
  'Kampaň už probíhá.': 'A campaign is already in progress.',
  'Pokladna nemá schválené účty.': 'The treasury has no approved accounts.',
  'Kabinet se sestavuje.': 'The cabinet is being formed.',
  'Mimořádná pomoc už probíhá.': 'An emergency programme is already running.',
  'Čerpání rozpočtu je pozastaveno.': 'Budget execution is suspended.',
  'Kontrola už probíhá.': 'An audit is in progress.',
  'Vlastní strana už byla založena.': 'A party has already been registered.',
  'Dosud neexistuje stranický systém.': 'There is no party system yet.',
  'Stát už je členem OSN.': 'The country already belongs to the UN.',
  'Po neúspěšné žádosti platí půlroční lhůta.': 'Wait six months after a failed application.',
  'Neutralita nepřipouští útočnou válku.': 'Neutrality rules out offensive war.',
  'Země nemá dostupné ozbrojené síly.': 'No armed forces are available.',
  'Země není ve válce.': 'The country is not at war.',
  'Nedostatek kreditů nebo již zadaná rezervace.': 'Insufficient credits or an existing reservation.',
}
export function explain(text: string | null | undefined) {
  return text ? language.value === 'en' ? english[text] ?? text : t(text) : ''
}
