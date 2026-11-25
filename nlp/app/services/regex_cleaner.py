import re

class RegexCleaner:
    # 1. ССЫЛКИ
    URL_REGEX = re.compile(
        r'(?:https?://[^\s\)\],]+|(?:www\.)?[a-zA-Z0-9-]+\.(?:ru|com|io|me|cc|org|net|uz|kz|ee|nl|de)/[^\s\)\],]+)',
        re.IGNORECASE
    )

    # 2. EMAIL
    EMAIL_REGEX = re.compile(
        r'[a-zA-Z0-9_.+-]+@[a-zA-Z0-9-]+(?:\.[a-zA-Z0-9-]+)*\.[a-zA-Z]{2,}',
        re.IGNORECASE
    )

    # 3. ИНН С КОНТЕКСТОМ (до телефонов)
    INN_CONTEXT_REGEX = re.compile(r'(?i)(?:инн[\s:№]*)\b(\d{10}|\d{12})\b')
    INN_STRICT_REGEX = re.compile(r'(?<!\d)(?:\d{10}|\d{12})(?!\d)')

    # 4. ТЕЛЕФОНЫ
    RU_PHONE_REGEX = re.compile(
        r'(?<!\d)(?:\+7|8)[\s\-\(]*\d{3}[\s\-\)]*\d{3}[\s\-]*\d{2}[\s\-]*\d{2}(?!\d)'
    )
    INTL_PHONE_REGEX = re.compile(
        r'\+(?!7\b)\d{1,3}[\s\-\(]*\d{1,4}[\s\-\)]*\d{2,4}[\s\-]*\d{2,4}(?:[\s\-]*\d{2,4})?\b'
    )

    # 5. СНИЛС И ДОКУМЕНТЫ (разделено на паспорт и ВНЖ)
    SNILS_REGEX = re.compile(r'\b\d{3}-\d{3}-\d{3}[\s\-]\d{2}\b')
    PASSPORT_REGEX = re.compile(
        r'(?i)(?:серия\s*)?\b\d{2}\s*\d{2}\s*(?:№|номер)?\s*\d{6}\b'
    )
    RESIDENCE_PERMIT_REGEX = re.compile(
        r'(?i)(?:Kennismigrant\s+ID|ВНЖ(?:\s+РФ)?)\s*(?:№|:)?\s*(?:[A-Za-z]{1,4}\d{5,10}|\d{2,4}\s+\d{5,8})\b'
    )
    DOC_REGEX = re.compile(
        r'(?:\b(?:внж|серия|паспорт)\b|№)\s*(?:рф|№|:)?\s*(?:[A-Za-z]{1,4})?\d{2,10}(?:\s+\d{4,8})?\b',
        re.IGNORECASE
    )

    # 6. ДАТЫ
    DATE_REGEX = re.compile(r'\b\d{2}[./]\d{2}[./]\d{4}\b')

    # 7. НИКНЕЙМЫ
    HANDLE_REGEX = re.compile(r'(?<![\w.+-])@[a-zA-Z0-9_]{3,32}\b')

    # 8. АДРЕСА (единый захват улицы + дома/квартиры для красивого сохранения в masked_entities.addresses)
    FULL_ADDRESS_REGEX = re.compile(
        r'(?:(?:ул\.|улица|пр-кт|проспект|б-р|бульвар|пл\.|площадь|пер\.|переулок|наб\.|набережная)\s+[^,\n\)]+(?:,\s*(?:д\.|дом|корп\.|стр\.|кв\.|оф\.|Apt\.|лит\.)[^,\n\)]+)*'
        r'|(?:Prinsengracht|Torstraße)\s+\d+[A-Za-z]?(?:,\s*(?:Apt\.|кв\.|оф\.)\s*\d+[A-Za-z]?)?)',
        re.IGNORECASE
    )
    BUILDING_REGEX = re.compile(
        r'(?:д\.|дом|корп\.|стр\.|кв\.|оф\.|Apt\.|лит\.\s*[А-Яа-яA-Za-z])\s*\d*[а-яА-Яa-zA-Z0-9/\-]*(?:,\s*(?:корп\.|стр\.|кв\.|оф\.|Apt\.)\s*\d+[а-яА-Яa-zA-Z0-9/\-]*)*',
        re.IGNORECASE
    )

    # 9. ОРГАНИЗАЦИИ-ЮРЛИЦА
    LEGAL_ORG_PREFIX = re.compile(
        r'\b(?:ООО|ПАО|АО|ЗАО|ОАО|ИП|ФГУП|МУП|АНО|ТОО|ОсОО|LLC|GmbH|Inc\.?|Ltd\.?)\s*(?:[«"][^»"\n]+[»"]|[\w\dА-Яа-яЁё -]+(?=[\s,(—-]|$))',
        re.IGNORECASE
    )
    # Суффиксные (исправлено: (?=\s|$|[,;(—-]) вместо \b, чтобы ловить B.V., Inc., Ltd.)
    LEGAL_ORG_SUFFIX = re.compile(
        r'\b[A-Za-z0-9А-Яа-яЁё][A-Za-z0-9А-Яа-яЁё -]{1,35}\s+(?:OÜ|GmbH|LLC|AG|BV|B\.V\.|Inc\.?|Ltd\.?)(?=\s|$|[,;(—-])',
        re.IGNORECASE
    )