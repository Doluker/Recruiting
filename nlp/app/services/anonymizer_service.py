from natasha import Doc
from app.core.config import settings
from app.schemas.anonymization import ExtractedEntities, AnonymizeResponse
from app.services.natasha_engine import NatashaEngine
from app.services.regex_cleaner import RegexCleaner

class AnonymizerService:
    def __init__(self):
        self.engine = NatashaEngine.get_instance()

    def process(self, raw_text: str) -> AnonymizeResponse:
        # 1. Шаг 1: Быстрое вырезание email и телефонов регулярками
        text_step1, emails, phones = RegexCleaner.extract_and_mask(
            raw_text, 
            email_mask=settings.MASK_EMAIL, 
            phone_mask=settings.MASK_PHONE
        )

        # 2. Шаг 2: Морфологический и NER анализ Natasha
        doc = Doc(text_step1)
        doc.segment(self.engine.segmenter)
        doc.tag_morph(self.engine.morph_tagger)
        doc.tag_ner(self.engine.ner_tagger)

        # Нормализация сущностей
        for span in doc.spans:
            span.normalize(self.engine.morph_vocab)

        names = []
        organizations = []
        locations = []

        # Разделяем по типам (PER = персона, ORG = организация, LOC = локация)
        for span in doc.spans:
            if span.type == "PER":
                names.append(span.text)
            elif span.type == "ORG":
                organizations.append(span.text)
            elif span.type == "LOC":
                locations.append(span.text)

        # Маскируем в тексте (от самых длинных совпадений к коротким, чтобы не ломать подстроки)
        anonymized_text = text_step1
        for name in sorted(set(names), key=len, reverse=True):
            anonymized_text = anonymized_text.replace(name, settings.MASK_NAME)
        for org in sorted(set(organizations), key=len, reverse=True):
            anonymized_text = anonymized_text.replace(org, settings.MASK_ORG)
        for loc in sorted(set(locations), key=len, reverse=True):
            anonymized_text = anonymized_text.replace(loc, settings.MASK_LOC)

        # Выделяем первое найденное ФИО кандидата
        first_name, last_name, patronymic, full_name = None, None, None, None
        if names:
            full_name = names[0]
            parts = full_name.split()
            if len(parts) >= 2:
                last_name = parts[0]
                first_name = parts[1]
                if len(parts) >= 3:
                    patronymic = parts[2]

        entities = ExtractedEntities(
            full_name=full_name,
            first_name=first_name,
            last_name=last_name,
            patronymic=patronymic,
            phones=phones,
            emails=emails,
            organizations=list(set(organizations)),
            locations=list(set(locations)),
        )

        return AnonymizeResponse(
            anonymized_text=anonymized_text,
            entities=entities
        )