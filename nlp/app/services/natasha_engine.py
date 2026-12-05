from natasha import (
    Segmenter,
    NewsEmbedding,
    NewsMorphTagger,
    NewsNERTagger,
)


class NatashaEngine:
    _instance = None

    def __init__(self):
        self.segmenter = Segmenter()
        self.emb = NewsEmbedding()
        self.morph_tagger = NewsMorphTagger(self.emb)
        self.ner_tagger = NewsNERTagger(self.emb)

    @classmethod
    def get_instance(cls) -> "NatashaEngine":
        if cls._instance is None:
            cls._instance = cls()
        return cls._instance
