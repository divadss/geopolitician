export const openingDate = '2000-01-01'
export const euroMembers = 'AUT BEL FIN FRA DEU IRL ITA LUX NLD PRT ESP'.split(' ')
export const natoMembers = 'BEL CAN CZE DNK FRA DEU GRC HUN ISL ITA LUX NLD NOR POL PRT ESP TUR GBR USA'.split(' ')
export const federalOwners = { MNE: 'SRB', SDS: 'SDN' }

export const openingTerritories = {
  SRB: { name: 'Federal Republic of Yugoslavia', source: 'yugoslavia', flag: 'rs-2000' },
  MNE: { status: 'Constituent territory', sovereign: 'SRB', administration: 'Republic of Montenegro', source: 'yugoslavia' },
  SDS: { status: 'Constituent territory', sovereign: 'SDN', administration: 'Southern Sudan', source: 'sudan' },
  KOS: { status: 'International administration', sovereign: 'SRB', administration: 'United Nations interim administration', source: 'kosovo', flag: 'un', flagStatus: 'Administration flag' },
  TLS: { status: 'International administration', administration: 'United Nations transitional administration', source: 'timor', flag: 'un', flagStatus: 'Administration flag' },
  SAH: { status: 'Disputed territory', administration: 'Western Sahara disputed administration', source: 'sahara', flag: 'eh', flagStatus: 'Disputed variant' },
  PSX: { status: 'Territories under interim self-government', administration: 'Palestinian Authority', source: 'palestine' },
  TWN: { status: 'Disputed international status', administration: 'Republic of China', source: 'taiwan' },
  COK: { status: 'Self-governing in free association', administration: 'Cook Islands', source: 'freeAssociation' },
  NIU: { status: 'Self-governing in free association', administration: 'Niue', source: 'freeAssociation' },
  SWZ: { name: 'Swaziland', source: 'oau' },
  MKD: { name: 'Republic of Macedonia', source: 'un1999' },
  MNG: {
    flagStatus: 'Documented national design', flagVerifiedYear: 1992,
    flagEvidence: 'https://en.constitutionalcourt.mn/the-constitution-of-mongolia/',
  },
}

export const regionNames = {
  'DK-84': 'Capital Region of Denmark',
  'CZ-31': 'Budějovický Region',
  'CZ-63': 'Jihlavský Region',
  'CZ-64': 'Brněnský Region',
  'CZ-80': 'Ostravský Region',
}

export const regionalFlags = {
  HKG: 'hk', MAC: 'mo', GRL: 'gl', FRO: 'fo', PRI: 'pr', NCL: 'nc', PYF: 'pf',
  GUM: 'gu', BMU: 'bm', CYM: 'ky', AIA: 'ai', FLK: 'fk', GIB: 'gi', MSR: 'ms',
  TCA: 'tc', VGB: 'vg', VIR: 'vi', ASM: 'as', COK: 'ck', NIU: 'nu', TKL: 'tk',
}

export const monetaryUnions = [
  { id: 'EUR', authority: 'European Central Bank · Eurosystem', members: euroMembers, source: 'euro' },
  { id: 'XCD', authority: 'Eastern Caribbean Central Bank', members: 'ATG DMA GRD KNA LCA VCT'.split(' '), source: 'eccb' },
  { id: 'XOF', authority: 'Central Bank of West African States', members: 'BEN BFA CIV GNB MLI NER SEN TGO'.split(' '), source: 'bceao' },
  { id: 'XAF', authority: 'Bank of Central African States', members: 'CAF CMR COG GAB GNQ TCD'.split(' '), source: 'beac' },
  { id: 'CHF', authority: 'Swiss National Bank', members: ['CHE', 'LIE'], source: 'snb' },
]

export const localCurrency = {
  CAN: 'Bank of Canada', CZE: 'Czech National Bank', GBR: 'Bank of England', USA: 'Federal Reserve',
  CHN: 'People’s Bank of China', JPN: 'Bank of Japan', NOR: 'Norges Bank', SWE: 'Sveriges Riksbank',
  AUS: 'Reserve Bank of Australia', NZL: 'Reserve Bank of New Zealand', IND: 'Reserve Bank of India',
  ZAF: 'South African Reserve Bank', RUS: 'Bank of Russia', KOR: 'Bank of Korea', BRA: 'Central Bank of Brazil',
  TUR: 'Central Bank of the Republic of Turkey', PAK: 'State Bank of Pakistan', LSO: 'Central Bank of Lesotho',
  MAR: 'Bank Al-Maghrib', MEX: 'Bank of Mexico', TWN: 'Central Bank of China', ARG: 'Central Bank of Argentina',
  PAN: 'National Bank of Panama', SDN: 'Bank of Sudan', SRB: 'National Bank of Yugoslavia',
}

export const currencyRevisions = {
  AND: { historicalCode: 'ESP', cash: ['ESP', 'FRF'], source: 'microstates', virtual: 'Andorran accounting unit' },
  MCO: { historicalCode: 'FRF', cash: ['FRF'], source: 'microstates', virtual: 'Monégasque franc' },
  SMR: { historicalCode: 'ITL', cash: ['ITL'], source: 'microstates', virtual: 'Sammarinese lira' },
  VAT: { historicalCode: 'ITL', cash: ['ITL'], source: 'microstates', virtual: 'Vatican lira' },
  KIR: { virtual: 'Kiribati accounting dollar' },
  NRU: { virtual: 'Nauruan accounting dollar' },
  TUV: { virtual: 'Tuvaluan accounting dollar' },
  FSM: { virtual: 'Micronesian accounting dollar' },
  MHL: { virtual: 'Marshall Islands accounting dollar' },
  PLW: { virtual: 'Palauan accounting dollar' },
  COK: { virtual: 'Cook Islands accounting dollar' },
  NIU: { virtual: 'Niuean accounting dollar' },
  KOS: { virtual: 'Kosovo accounting mark', source: 'kosovoCurrency' },
  TLS: { historicalCode: 'IDR', cash: ['IDR', 'USD', 'AUD'], virtual: 'East Timorese accounting rupiah', source: 'money-imf-timor' },
  SAH: { historicalCode: 'MAD', cash: ['MAD'], virtual: 'Western Sahara accounting dirham', source: 'sahara', quality: 'Estimated in a disputed administration' },
  PSX: { virtual: 'Palestinian accounting unit', cash: ['ILS', 'JOD', 'USD'], source: 'palestineCurrency' },
  LSO: { historicalCode: 'LSL', cash: ['LSL', 'ZAR'], source: 'cma' },
  NAM: { cash: ['NAD', 'ZAR'], source: 'cma' },
  SWZ: { cash: ['SZL', 'ZAR'], source: 'cma' },
  PAN: { cash: ['PAB', 'USD'] },
  CUB: { cash: ['CUP', 'CUC', 'USD'], source: 'money-eclac-cuba-cash' },
  BTN: { cash: ['BTN', 'INR'] },
  MDG: { historicalCode: 'MGF' },
}

export const euroCash = { AUT: 'ATS', BEL: 'BEF', FIN: 'FIM', FRA: 'FRF', DEU: 'DEM', IRL: 'IEP',
  ITA: 'ITL', LUX: 'LUF', NLD: 'NLG', PRT: 'PTE', ESP: 'ESP' }
export const euroConversion = { ESP: 166.386, FRF: 6.55957, ITL: 1936.27 }
export const openingPegs = {
  ARE: ['USD', 3.6725], ARG: ['USD', 1], BHR: ['USD', 0.376], BHS: ['USD', 1],
  BLZ: ['USD', 2], BRB: ['USD', 2], DJI: ['USD', 177.721], JOR: ['USD', 0.709],
  LBN: ['USD', 1507.5], LTU: ['USD', 4], OMN: ['USD', 0.3845], PAN: ['USD', 1],
  QAT: ['USD', 3.64], SAU: ['USD', 3.75], XCD: ['USD', 2.7],
  XOF: ['EUR', 655.957], XAF: ['EUR', 655.957], BGR: ['EUR', 1.95583],
  BIH: ['EUR', 1.95583], EST: ['EUR', 15.64664], BTN: ['INR', 1],
  LSO: ['ZAR', 1], NAM: ['ZAR', 1], SWZ: ['ZAR', 1],
}

export const organizations = [
  ['EU', 'European Union', '1993-11-01', [...euroMembers, 'DNK', 'GRC', 'SWE', 'GBR'], 'eu',
    'European Council, Council of the European Union, European Commission and European Parliament under the Amsterdam Treaty.'],
  ['NATO', 'North Atlantic Treaty Organization', '1949-08-24', natoMembers, 'nato',
    'The North Atlantic Council makes decisions by consensus. The North Atlantic Treaty includes a collective-defense commitment.'],
  ['ASEAN', 'Association of Southeast Asian Nations', '1967-08-08', 'BRN KHM IDN LAO MYS MMR PHL SGP THA VNM'.split(' '), 'asean',
    'Heads of government meet at the ASEAN Summit. Decisions follow consultation and consensus.'],
  ['EFTA', 'European Free Trade Association', '1960-05-03', ['CHE', 'ISL', 'LIE', 'NOR'], 'efta',
    'The EFTA Council governs the association. Iceland, Liechtenstein and Norway also participate in the European Economic Area.'],
  ['MERCOSUR', 'Southern Common Market', '1991-11-29', ['ARG', 'BRA', 'PRY', 'URY'], 'mercosur',
    'The Common Market Council directs the bloc under the Treaty of Asunción and the Ouro Preto Protocol.'],
  ['OAU', 'Organization of African Unity', '1963-05-25',
    'DZA AGO BEN BWA BFA BDI CMR CPV CAF TCD COM COG COD CIV DJI EGY GNQ ERI ETH GAB GMB GHA GIN GNB KEN LSO LBR LBY MDG MWI MLI MRT MUS MOZ NAM NER NGA RWA SAH STP SEN SYC SLE SOM ZAF SDN SWZ TZA TGO TUN UGA ZMB ZWE'.split(' '), 'oau',
    'The Assembly of Heads of State and Government directs cooperation under the OAU Charter. The Sahrawi Arab Democratic Republic holds the Western Sahara seat.'],
  ['APEC', 'Asia-Pacific Economic Cooperation', '1989-11-07',
    'AUS BRN CAN CHL CHN IDN JPN KOR MYS MEX NZL PNG PER PHL RUS SGP TWN THA USA VNM'.split(' '), 'apec',
    'APEC works by consensus and voluntary cooperation. Hong Kong, China and Chinese Taipei participate as separate economies.'],
  ['GCC', 'Gulf Cooperation Council', '1981-05-25', ['ARE', 'BHR', 'KWT', 'OMN', 'QAT', 'SAU'], 'gcc',
    'The Supreme Council oversees cooperation under the GCC Charter. Each member is represented by its head of state.'],
  ['SAARC', 'South Asian Association for Regional Cooperation', '1985-12-08',
    ['BGD', 'BTN', 'IND', 'LKA', 'MDV', 'NPL', 'PAK'], 'saarc',
    'Heads of government meet at summits and decisions are taken unanimously under the Charter.'],
]

export const assurances = [
  { name: 'North Atlantic Treaty · Article 5', kind: 'Collective defense', since: '1949-08-24', providers: natoMembers, recipients: natoMembers, source: 'natoTreaty' },
  { name: 'Budapest Memoranda', kind: 'Security assurances', since: '1994-12-05', providers: ['RUS', 'GBR', 'USA'], recipients: ['BLR', 'KAZ', 'UKR'], source: 'budapest' },
  { name: 'United States–Japan Security Treaty', kind: 'Bilateral defense treaty', since: '1960-06-23', providers: ['USA', 'JPN'], recipients: ['JPN', 'USA'], source: 'japanTreaty' },
  { name: 'United States–Republic of Korea Mutual Defense Treaty', kind: 'Bilateral defense treaty', since: '1954-11-17', providers: ['USA', 'KOR'], recipients: ['KOR', 'USA'], source: 'koreaTreaty' },
]

export const religionAliases = Object.fromEntries((
  'BHM:BHS HAI:HTI TRI:TTO BAR:BRB GRN:GRD SLU:LCA SVG:VCT AAB:ATG SKN:KNA GUA:GTM HON:HND SAL:SLV COS:CRI PAR:PRY URU:URY UKG:GBR IRE:IRL NTH:NLD FRN:FRA MNC:MCO SPN:ESP POR:PRT GMY:DEU CZR:CZE SLO:SVK SNM:SMR MAC:MKD CRO:HRV YUG:SRB BOS:BIH BUL:BGR MLD:MDA ROM:ROU LAT:LVA LIT:LTU GRG:GEO SWD:SWE DEN:DNK ICE:ISL CAP:CPV EQG:GNQ GAM:GMB MAA:MRT NIR:NER CDI:CIV GUI:GIN BFO:BFA SIE:SLE TOG:TGO CAO:CMR NIG:NGA CEN:CAF CHA:TCD CON:COG DRC:COD TAZ:TZA BUI:BDI ANG:AGO MZM:MOZ ZAM:ZMB ZIM:ZWE MAW:MWI SAF:ZAF LES:LSO BOT:BWA SWA:SWZ MAG:MDG MAS:MUS SEY:SYC MOR:MAR ALG:DZA LIB:LBY SUD:SDN LEB:LBN KUW:KWT BAH:BHR UAE:ARE OMA:OMN TAJ:TJK KYR:KGZ KZK:KAZ MON:MNG TAW:TWN ROK:KOR BHU:BTN BNG:BGD MYA:MMR SRI:LKA MAD:MDV NEP:NPL THI:THA CAM:KHM DRV:VNM MAL:MYS SIN:SGP BRU:BRN PHI:PHL INS:IDN AUL:AUS NEW:NZL VAN:VUT SOL:SLB FIJ:FJI NAU:NRU MSI:MHL PAL:PLW'
).split(' ').map(item => item.split(':')))
