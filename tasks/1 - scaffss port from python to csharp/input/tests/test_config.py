"""Tests for config.json variables ({{ name }} substitution).

scaffss.py does its work at import time, so each test builds a throwaway
input folder and runs the script as a subprocess, then inspects the output.

Run from the repo root with:
    python3.12 -m unittest discover -s tests
"""

import json
import os
import subprocess
import sys
import tempfile
import unittest

SCRIPT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "src", "scaffss.py")


class ScaffssTestCase(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.input = os.path.join(self._tmp.name, "input")
        self.output = os.path.join(self._tmp.name, "output")
        os.makedirs(os.path.join(self.input, "scaffold"))
        os.makedirs(os.path.join(self.input, "components"))
        os.makedirs(self.output)

    def write(self, relative_path, content):
        path = os.path.join(self.input, relative_path)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w") as handle:
            handle.write(content)

    def write_config(self, config):
        self.write("config.json", json.dumps(config))

    def build(self):
        return subprocess.run(
            [sys.executable, SCRIPT, "-i", self.input, "-o", self.output],
            capture_output=True,
            text=True,
        )

    def build_ok(self):
        result = self.build()
        self.assertEqual(result.returncode, 0, msg=result.stderr)
        return result

    def build_fails(self):
        result = self.build()
        self.assertNotEqual(result.returncode, 0, msg="build was expected to fail")
        return result

    def read_output(self, relative_path):
        with open(os.path.join(self.output, relative_path)) as handle:
            return handle.read()


class ConfigLoadingTests(ScaffssTestCase):
    def test_no_config_file_builds_and_leaves_pages_unchanged(self):
        self.write("scaffold/index.html", "<p>hello</p>\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "<p>hello</p>\n")

    def test_valid_object_is_loaded(self):
        self.write_config({"version": "1.0.0"})
        self.write("scaffold/index.html", "<p>{{ version }}</p>\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "<p>1.0.0</p>\n")

    def test_non_object_config_is_rejected(self):
        for config in ([1, 2], "text", 42):
            with self.subTest(config=config):
                self.write_config(config)
                self.write("scaffold/index.html", "<p>hi</p>\n")
                result = self.build_fails()
                self.assertIn("must contain a JSON object", result.stderr)

    def test_invalid_json_fails_the_build(self):
        # Currently surfaces as a JSONDecodeError traceback; only the failure is asserted.
        self.write("config.json", "{not json")
        self.write("scaffold/index.html", "<p>hi</p>\n")
        self.build_fails()


class SubstitutionTests(ScaffssTestCase):
    def test_variable_in_html_page(self):
        self.write_config({"title": "Home"})
        self.write("scaffold/index.html", "<title>{{ title }}</title>\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "<title>Home</title>\n")

    def test_variable_in_css_page(self):
        self.write_config({"colour": "#fff"})
        self.write("scaffold/style.css", "body { color: {{ colour }}; }\n")
        self.build_ok()
        self.assertEqual(self.read_output("style.css"), "body { color: #fff; }\n")

    def test_whitespace_inside_braces_is_optional(self):
        self.write_config({"v": "X"})
        self.write("scaffold/index.html", "{{v}}|{{ v }}|{{   v   }}\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "X|X|X\n")

    def test_multiple_variables_on_one_line(self):
        self.write_config({"a": "1", "b": "2"})
        self.write("scaffold/index.html", "{{ a }}-{{ b }}-{{ a }}\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "1-2-1\n")

    def test_non_string_values_use_python_str(self):
        # Pins current behaviour: booleans and null render as Python's True/None.
        self.write_config({"n": 1, "f": 1.5, "t": True, "z": None})
        self.write("scaffold/index.html", "{{ n }} {{ f }} {{ t }} {{ z }}\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "1 1.5 True None\n")

    def test_variables_in_component_are_replaced_and_indentation_kept(self):
        self.write_config({"year": "2026"})
        self.write("components/footer.html", "<footer>\n  (c) {{ year }}\n</footer>\n")
        self.write("scaffold/index.html", "<body>\n    {{{ footer.html }}}\n</body>\n")
        self.build_ok()
        self.assertEqual(
            self.read_output("index.html"),
            "<body>\n    <footer>\n      (c) 2026\n    </footer>\n</body>\n",
        )

    def test_variables_in_nested_scaffold_folder(self):
        self.write_config({"v": "ok"})
        self.write("scaffold/blog/post.html", "{{ v }}\n")
        self.build_ok()
        self.assertEqual(self.read_output(os.path.join("blog", "post.html")), "ok\n")


class NonSubstitutionTests(ScaffssTestCase):
    def test_component_include_is_not_treated_as_variable(self):
        self.write_config({})
        self.write("components/comp.html", "<p>component</p>\n")
        self.write("scaffold/index.html", "{{{ comp.html }}}\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "<p>component</p>\n")

    def test_invalid_identifiers_are_left_alone(self):
        self.write_config({})
        content = "{{ 1abc }} {{ a-b }} {{ }}\n"
        self.write("scaffold/index.html", content)
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), content)

    def test_values_are_not_expanded_recursively(self):
        self.write_config({"outer": "{{ inner }}", "inner": "nope"})
        self.write("scaffold/index.html", "{{ outer }}\n")
        self.build_ok()
        self.assertEqual(self.read_output("index.html"), "{{ inner }}\n")

    def test_other_file_types_are_copied_verbatim(self):
        self.write_config({"version": "1.0.0"})
        self.write("scaffold/app.js", "const v = '{{ version }}';\n")
        self.build_ok()
        self.assertEqual(self.read_output("app.js"), "const v = '{{ version }}';\n")


class UnknownVariableTests(ScaffssTestCase):
    def test_unknown_variable_in_page_names_the_page(self):
        self.write_config({})
        self.write("scaffold/index.html", "{{ missing }}\n")
        result = self.build_fails()
        self.assertIn("Unknown variable 'missing'", result.stderr)
        self.assertIn(os.path.join("scaffold", "index.html"), result.stderr)

    def test_unknown_variable_without_config_file_fails(self):
        self.write("scaffold/index.html", "{{ missing }}\n")
        result = self.build_fails()
        self.assertIn("Unknown variable 'missing'", result.stderr)

    def test_unknown_variable_in_component_names_the_component(self):
        self.write_config({})
        self.write("components/footer.html", "{{ missing }}\n")
        self.write("scaffold/index.html", "{{{ footer.html }}}\n")
        result = self.build_fails()
        self.assertIn("Unknown variable 'missing'", result.stderr)
        self.assertIn(os.path.join("components", "footer.html"), result.stderr)
        self.assertNotIn("index.html", result.stderr)


if __name__ == "__main__":
    unittest.main()
