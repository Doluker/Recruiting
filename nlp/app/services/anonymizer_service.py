import re
from datetime import datetime
from natasha import Doc
from app.core.config import settings
from app.schemas.anonymization import (
    PiiVault, ContactsVault, DocumentsVault, MaskedEntitiesVault, AnonymizeResponse
)
from app.services.natasha_engine import NatashaEngine
from app.services.regex_cleaner import RegexCleaner

HEADER_STOP_WORDS = {
    "резюме", "curriculum", "vitae", "cv", "должность", "позиция",
    "senior", "middle", "junior", "lead", "developer", "инженер",
    "разработчик", "контакты", "опыт", "навыки", "информация"
}

class AnonymizerService:
    def __init__(self):
        self.engine = NatashaEngine.get_instance()

    @staticmethod
    def _calculate_age(birth_date_str: str | None) -> int | None:
        if not birth_date_str:
            return None
        for fmt in ("%d.%m.%Y", "%d/%m/%Y"):
            try:
                dob = datetime.strptime(birth_date_str, fmt)
                today = datetime.today()
                return today.year - dob.year - ((today.month, today.day) < (dob.month, dob.day))
            except ValueError:
                continue
        return None

    def process(self, raw_text: str) -> AnonymizeResponse:
        lines = raw_text.splitlines()

        candidate_raw_name = None
        candidate_first_name = None
        candidate_last_name = None
        candidate_patronymic = None

        # 1. Эвристика шапки
        for line in lines:
            trimmed = line.strip()
            if not trimmed:
                continue
            lower_line = trimmed.lower()
            if not any(stop in lower_line for stop in HEADER_STOP_WORDS) and "@" not in trimmed and "+" not in trimmed and len(trimmed) <= 100:
                candidate_raw_name = trimmed
                clean_name = re.sub(r'\(.*?\)', '', trimmed).strip()
                name_parts = clean_name.split()
                if len(name_parts) >= 2:
                    candidate_last_name = name_parts[0]
                    candidate_first_name = name_parts[1]
                    if len(name_parts) >= 3:
                        candidate_patronymic = " ".join(name_parts[2:])
                elif len(name_parts) == 1:
                    candidate_first_name = name_parts[0]
                break

        all_links = []
        all_handles = []
        all_inns = []
        all_snils = []
        all_passports = []
        all_permits = []
        all_dates = []
        all_phones = []
        all_emails = []
        all_addresses = []
        org_to_placeholder: dict[str, str] = {}

        processed_lines = []

        for line in lines:
            if not line.strip():
                processed_lines.append(line)
                continue

            current_line = line
            spans_to_replace = []

            if candidate_raw_name and candidate_raw_name in current_line:
                idx = current_line.find(candidate_raw_name)
                spans_to_replace.append((idx, idx + len(candidate_raw_name), settings.MASK_NAME))

            # 2. NER для рекомендателей (PER)
            doc = Doc(current_line)
            doc.segment(self.engine.segmenter)
            doc.tag_morph(self.engine.morph_tagger)
            doc.tag_ner(self.engine.ner_tagger)

            for span in doc.spans:
                if span.type == "PER":
                    name_candidate = span.text.strip().strip("«»\"'(),.:; \t\r")
                    words = name_candidate.split()
                    if len(words) >= 2 and all(w[0].isupper() for w in words if w):
                        spans_to_replace.append((span.start, span.stop, settings.MASK_NAME))

            # 3. Последовательный сбор регулярками
            for match in RegexCleaner.URL_REGEX.finditer(current_line):
                url = match.group().strip().rstrip(".,;)")
                all_links.append(url)
                spans_to_replace.append((match.start(), match.start() + len(url), "[ССЫЛКА]"))

            for match in RegexCleaner.EMAIL_REGEX.finditer(current_line):
                email = match.group().strip().rstrip(".,;)")
                all_emails.append(email)
                spans_to_replace.append((match.start(), match.start() + len(email), settings.MASK_EMAIL))

            for match in RegexCleaner.INN_CONTEXT_REGEX.finditer(current_line):
                inn = match.group(1).strip()
                all_inns.append(inn)
                spans_to_replace.append((match.start(1), match.end(1), "[ИНН]"))

            for match in RegexCleaner.RESIDENCE_PERMIT_REGEX.finditer(current_line):
                permit = match.group().strip()
                all_permits.append(permit)
                spans_to_replace.append((match.start(), match.end(), "[ДОКУМЕНТ]"))

            for match in RegexCleaner.PASSPORT_REGEX.finditer(current_line):
                passport = match.group().strip()
                all_passports.append(passport)
                spans_to_replace.append((match.start(), match.end(), "[ДОКУМЕНТ]"))

            for match in RegexCleaner.RU_PHONE_REGEX.finditer(current_line):
                phone = match.group().strip()
                all_phones.append(phone)
                spans_to_replace.append((match.start(), match.end(), settings.MASK_PHONE))

            for match in RegexCleaner.INTL_PHONE_REGEX.finditer(current_line):
                phone = match.group().strip()
                all_phones.append(phone)
                spans_to_replace.append((match.start(), match.end(), settings.MASK_PHONE))

            for match in RegexCleaner.SNILS_REGEX.finditer(current_line):
                snils = match.group().strip()
                all_snils.append(snils)
                spans_to_replace.append((match.start(), match.end(), "[СНИЛС]"))

            for match in RegexCleaner.DOC_REGEX.finditer(current_line):
                spans_to_replace.append((match.start(), match.end(), "[ДОКУМЕНТ]"))

            for match in RegexCleaner.INN_STRICT_REGEX.finditer(current_line):
                inn = match.group().strip()
                all_inns.append(inn)
                spans_to_replace.append((match.start(), match.end(), "[ИНН]"))

            for match in RegexCleaner.DATE_REGEX.finditer(current_line):
                all_dates.append(match.group().strip())
                spans_to_replace.append((match.start(), match.end(), "[ДАТА]"))

            for match in RegexCleaner.HANDLE_REGEX.finditer(current_line):
                handle = match.group().strip()
                all_handles.append(handle)
                spans_to_replace.append((match.start(), match.end(), "[НИКНЕЙМ]"))

            for match in RegexCleaner.FULL_ADDRESS_REGEX.finditer(current_line):
                addr = match.group().strip().rstrip(", ")
                all_addresses.append(addr)
                spans_to_replace.append((match.start(), match.start() + len(addr), settings.MASK_LOC))

            for match in RegexCleaner.BUILDING_REGEX.finditer(current_line):
                addr_part = match.group().strip()
                spans_to_replace.append((match.start(), match.end(), settings.MASK_LOC))

            # Юрлица с нумерацией [ОРГАНИЗАЦИЯ_1], [ОРГАНИЗАЦИЯ_2]...
            for regex in (RegexCleaner.LEGAL_ORG_PREFIX, RegexCleaner.LEGAL_ORG_SUFFIX):
                for match in regex.finditer(current_line):
                    org = match.group().strip()
                    if org not in org_to_placeholder:
                        org_to_placeholder[org] = f"[ОРГАНИЗАЦИЯ_{len(org_to_placeholder) + 1}]"
                    spans_to_replace.append((match.start(), match.end(), org_to_placeholder[org]))

            # Исключаем пересечения
            non_overlapping = []
            last_end = -1
            for start, end, mask in sorted(spans_to_replace, key=lambda x: (x[0], -(x[1] - x[0]))):
                if start >= last_end:
                    non_overlapping.append((start, end, mask))
                    last_end = end

            for start, end, mask in sorted(non_overlapping, key=lambda x: x[0], reverse=True):
                current_line = current_line[:start] + mask + current_line[end:]

            processed_lines.append(current_line)

        anonymized_text = "\n".join(processed_lines)

        unique_links = list(dict.fromkeys(all_links))
        github_link = next((l for l in unique_links if any(d in l.lower() for d in ["github.com", "gitlab.com"])), None)
        linkedin_link = next((l for l in unique_links if "linkedin.com" in l.lower()), None)
        whatsapp_link = next((l for l in unique_links if "wa.me" in l.lower()), None)
        telegram_contact = next((l for l in unique_links if "t.me" in l.lower()), None)
        if not telegram_contact and all_handles:
            telegram_contact = all_handles[0]

        used_links = {x for x in (github_link, linkedin_link, whatsapp_link, telegram_contact) if x}
        other_links = [l for l in unique_links if l not in used_links]

        birth_date = all_dates[0] if all_dates else None
        age = self._calculate_age(birth_date)

        pii_vault = PiiVault(
            full_name=candidate_raw_name,
            first_name=candidate_first_name,
            last_name=candidate_last_name,
            patronymic=candidate_patronymic,
            birth_date=birth_date,
            age=age,
            contacts=ContactsVault(
                phones=list(dict.fromkeys(all_phones)),
                emails=list(dict.fromkeys(all_emails)),
                telegram=telegram_contact,
                whatsapp=whatsapp_link,
                github=github_link,
                linkedin=linkedin_link,
                handles=list(dict.fromkeys(all_handles)),
                other_links=other_links,
            ),
            documents=DocumentsVault(
                inn=all_inns[0] if all_inns else None,
                snils=all_snils[0] if all_snils else None,
                passport=all_passports[0] if all_passports else None,
                residence_permit=all_permits[0] if all_permits else None,
            ),
            masked_entities=MaskedEntitiesVault(
                organizations=list(org_to_placeholder.keys()),
                addresses=list(dict.fromkeys(all_addresses)),
            ),
        )

        return AnonymizeResponse(
            anonymized_text=anonymized_text,
            entities=pii_vault
        )