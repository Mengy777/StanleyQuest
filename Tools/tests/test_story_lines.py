import struct
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from export_story_lines import fit_captions, read_terms, split_caption


def integer(value):
    return struct.pack("<i", value)


def string(value):
    data = value.encode("utf8")
    return integer(len(data)) + data + bytes((-len(data)) % 4)


class StoryLinesTests(unittest.TestCase):
    def test_language_table_is_used(self):
        data = bytes(28) + string("I2Languages") + integer(0) * 3 + integer(1)
        data += string("Intro_1_00") + integer(0) + integer(2)
        data += string("English text") + string("Русский текст")
        data += integer(2) + bytes(4) + integer(0)
        data += integer(0) * 3 + integer(2)
        data += string("ENGLISH") + string("en") + integer(0)
        data += string("RUSSIAN") + string("ru") + integer(0)
        self.assertEqual(read_terms(data, "ru")["intro_1_00"], "Русский текст")
        with self.assertRaises(ValueError):
            read_terms(data, "xx")

    def test_split_and_fit(self):
        segments = split_caption("First sentence.<split=2.5>Second sentence.<split=5.0>")
        self.assertEqual(segments[1]["start"], 2.5)
        self.assertEqual(segments[-1], {"start": 5.0, "text": ""})
        fitted = fit_captions([{"start": 0, "text": "word " * 40}], 10, 40)
        self.assertTrue(all(len(part["text"]) <= 40 for part in fitted))
        self.assertEqual(fitted[0]["start"], 0)
        self.assertLess(fitted[-1]["start"], 10)


if __name__ == "__main__":
    unittest.main()
