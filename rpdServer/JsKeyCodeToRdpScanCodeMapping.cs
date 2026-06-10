/*
    Based on Myrtille: A native HTML4/5 Remote Desktop Protocol client.
    Copyright(c) 2014-2021 Cedric Coste
    Licensed under the Apache License, Version 2.0
*/

using System.Collections;

namespace rpdServer
{
    public class RdpScanCode
    {
        public int Value { get; private set; }
        public bool Extend { get; private set; }

        public RdpScanCode(int value, bool extend)
        {
            Value = value;
            Extend = extend;
        }
    }

    public static class JsKeyCodeToRdpScanCodeMapping
    {
        public static Hashtable MapTable { get; private set; }

        static JsKeyCodeToRdpScanCodeMapping()
        {
            MapTable = new Hashtable();

            MapTable.Add(8, new RdpScanCode(14, false));            // backspace
            MapTable.Add(9, new RdpScanCode(15, false));            // tab
            MapTable.Add(13, new RdpScanCode(28, false));           // enter
            MapTable.Add(16, new RdpScanCode(42, false));           // shift (left)
            MapTable.Add(17, new RdpScanCode(29, false));           // ctrl (left)
            MapTable.Add(18, new RdpScanCode(56, true));            // alt (right)
            MapTable.Add(19, new RdpScanCode(256, false));          // pause/break
            MapTable.Add(20, new RdpScanCode(58, false));           // caps lock
            MapTable.Add(27, new RdpScanCode(1, false));            // escape
            MapTable.Add(32, new RdpScanCode(57, false));           // space
            MapTable.Add(33, new RdpScanCode(73, true));            // page up
            MapTable.Add(34, new RdpScanCode(81, true));            // page down
            MapTable.Add(35, new RdpScanCode(79, true));            // end
            MapTable.Add(36, new RdpScanCode(71, true));            // home
            MapTable.Add(37, new RdpScanCode(75, true));            // left arrow
            MapTable.Add(38, new RdpScanCode(72, true));            // up arrow
            MapTable.Add(39, new RdpScanCode(77, true));            // right arrow
            MapTable.Add(40, new RdpScanCode(80, true));            // down arrow
            MapTable.Add(45, new RdpScanCode(82, true));            // insert
            MapTable.Add(46, new RdpScanCode(83, true));            // delete
            MapTable.Add(48, new RdpScanCode(11, false));           // 0
            MapTable.Add(49, new RdpScanCode(2, false));            // 1
            MapTable.Add(50, new RdpScanCode(3, false));            // 2
            MapTable.Add(51, new RdpScanCode(4, false));            // 3
            MapTable.Add(52, new RdpScanCode(5, false));            // 4
            MapTable.Add(53, new RdpScanCode(6, false));            // 5
            MapTable.Add(54, new RdpScanCode(7, false));            // 6
            MapTable.Add(55, new RdpScanCode(8, false));            // 7
            MapTable.Add(56, new RdpScanCode(9, false));            // 8
            MapTable.Add(57, new RdpScanCode(10, false));           // 9
            MapTable.Add(65, new RdpScanCode(30, false));           // a
            MapTable.Add(66, new RdpScanCode(48, false));           // b
            MapTable.Add(67, new RdpScanCode(46, false));           // c
            MapTable.Add(68, new RdpScanCode(32, false));           // d
            MapTable.Add(69, new RdpScanCode(18, false));           // e
            MapTable.Add(70, new RdpScanCode(33, false));           // f
            MapTable.Add(71, new RdpScanCode(34, false));           // g
            MapTable.Add(72, new RdpScanCode(35, false));           // h
            MapTable.Add(73, new RdpScanCode(23, false));           // i
            MapTable.Add(74, new RdpScanCode(36, false));           // j
            MapTable.Add(75, new RdpScanCode(37, false));           // k
            MapTable.Add(76, new RdpScanCode(38, false));           // l
            MapTable.Add(77, new RdpScanCode(50, false));           // m
            MapTable.Add(78, new RdpScanCode(49, false));           // n
            MapTable.Add(79, new RdpScanCode(24, false));           // o
            MapTable.Add(80, new RdpScanCode(25, false));           // p
            MapTable.Add(81, new RdpScanCode(16, false));           // q
            MapTable.Add(82, new RdpScanCode(19, false));           // r
            MapTable.Add(83, new RdpScanCode(31, false));           // s
            MapTable.Add(84, new RdpScanCode(20, false));           // t
            MapTable.Add(85, new RdpScanCode(22, false));           // u
            MapTable.Add(86, new RdpScanCode(47, false));           // v
            MapTable.Add(87, new RdpScanCode(17, false));           // w
            MapTable.Add(88, new RdpScanCode(45, false));           // x
            MapTable.Add(89, new RdpScanCode(21, false));           // y
            MapTable.Add(90, new RdpScanCode(44, false));           // z
            MapTable.Add(91, new RdpScanCode(347, true));           // left window key
            MapTable.Add(92, new RdpScanCode(348, true));           // right window key
            MapTable.Add(93, new RdpScanCode(0, true));             // select key
            MapTable.Add(96, new RdpScanCode(82, false));           // numpad 0
            MapTable.Add(97, new RdpScanCode(79, false));           // numpad 1
            MapTable.Add(98, new RdpScanCode(80, false));           // numpad 2
            MapTable.Add(99, new RdpScanCode(81, false));           // numpad 3
            MapTable.Add(100, new RdpScanCode(75, false));          // numpad 4
            MapTable.Add(101, new RdpScanCode(76, false));          // numpad 5
            MapTable.Add(102, new RdpScanCode(77, false));          // numpad 6
            MapTable.Add(103, new RdpScanCode(71, false));          // numpad 7
            MapTable.Add(104, new RdpScanCode(72, false));          // numpad 8
            MapTable.Add(105, new RdpScanCode(73, false));          // numpad 9
            MapTable.Add(106, new RdpScanCode(55, false));          // multiply
            MapTable.Add(107, new RdpScanCode(78, false));          // add
            MapTable.Add(109, new RdpScanCode(74, false));          // subtract
            MapTable.Add(110, new RdpScanCode(52, false));          // decimal point
            MapTable.Add(111, new RdpScanCode(53, true));           // divide
            MapTable.Add(112, new RdpScanCode(59, false));          // f1
            MapTable.Add(113, new RdpScanCode(60, false));          // f2
            MapTable.Add(114, new RdpScanCode(61, false));          // f3
            MapTable.Add(115, new RdpScanCode(62, false));          // f4
            MapTable.Add(116, new RdpScanCode(63, false));          // f5
            MapTable.Add(117, new RdpScanCode(64, false));          // f6
            MapTable.Add(118, new RdpScanCode(65, false));          // f7
            MapTable.Add(119, new RdpScanCode(66, false));          // f8
            MapTable.Add(120, new RdpScanCode(67, false));          // f9
            MapTable.Add(121, new RdpScanCode(68, false));          // f10
            MapTable.Add(122, new RdpScanCode(87, false));          // f11
            MapTable.Add(123, new RdpScanCode(88, false));          // f12
            MapTable.Add(144, new RdpScanCode(69, false));          // num lock
            MapTable.Add(145, new RdpScanCode(70, false));          // scroll lock
            MapTable.Add(186, new RdpScanCode(39, false));          // semi-colon
            MapTable.Add(187, new RdpScanCode(13, false));          // equal sign
            MapTable.Add(188, new RdpScanCode(51, false));          // comma
            MapTable.Add(189, new RdpScanCode(12, false));          // dash
            MapTable.Add(190, new RdpScanCode(52, false));          // period
            MapTable.Add(191, new RdpScanCode(53, false));          // forward slash
            MapTable.Add(192, new RdpScanCode(41, false));          // grave accent
            MapTable.Add(219, new RdpScanCode(26, false));          // open bracket
            MapTable.Add(220, new RdpScanCode(43, false));          // back slash
            MapTable.Add(221, new RdpScanCode(27, false));          // close bracket
            MapTable.Add(222, new RdpScanCode(40, false));          // single quote
            MapTable.Add(226, new RdpScanCode(86, false));          // lesser than
        }
    }
}
