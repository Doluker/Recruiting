import re
from typing import Tuple, List

class RegexCleaner:
    EMAIL_REGEX = re.compile(r"[a-zA-Z0-9_.+-]+@[a-zA-Z0-9-]+\.[a-zA-Z0-9-.]+")
    # Поддерживает форматы +7..., 8..., пробелы, тире и скобки
    PHONE_REGEX = re.compile(r"(?:\+7|8)[\s\-]?(?:\(?\d{3}\)?[\s\-]?)\d{3}[\s\-]?\d{2}[\s\-]?\d{2}")

    @classmethod
    def extract_and_mask(cls, text: str, email_mask: str, phone_mask: str) -> Tuple[str, List[str], List[str]]:
        emails = list(set(cls.EMAIL_REGEX.findall(text)))
        phones = list(set(cls.PHONE_REGEX.findall(text)))

        masked_text = text
        for email in emails:
            masked_text = masked_text.replace(email, email_mask)
        for phone in phones:
            masked_text = masked_text.replace(phone, phone_mask)

        return masked_text, emails, phones